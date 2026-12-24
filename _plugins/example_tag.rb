# Liquid tag for including example source files in a page.
#
#   {% example code/src/Cardinal.Web/Program.cs %}
#   {% example code/src/Cardinal.Web/Program.cs mark_lines="1, 5, 6, 7-10" %}
#
# Works like include_relative: the path is resolved relative to the directory
# of the page using the tag, and may contain Liquid variables.
#
# - Trailing whitespace and newlines are trimmed from the included file.
# - Files with a known extension (e.g. .cs, .bicep, .yml, .json) are rendered
#   as a syntax-highlighted code block inside a <figure class="example">, with
#   a <figcaption> giving the file path as written in the tag.
# - mark_lines highlights lines of the included file (numbered from 1).
#   Accepts single numbers and ranges, separated by commas. A line number past the end of the file is a build error, so
#   stale line numbers get noticed when the example code changes.
# - exclude_lines leaves lines out without a trace, e.g. code that depends on a
#   package the walkthrough hasn't installed yet:
#     {% example code/src/Cardinal.Web/Program.cs exclude_lines="6, 33" mark_lines="10, 32" %}
# - lines shows only an excerpt of the file. Wherever lines are skipped, a "..."
#   comment in the file's language shows that something has been left out:
#     {% example code/src/Cardinal.Web/Program.cs lines="6, 30-34" mark_lines="33" %}
#   Excerpts show line numbers: the file's own, with none on the "..." comments.
#   CSS draws them (_sass/custom/custom.scss), so they aren't copied with the code.
# - If every line of code shown is indented, the indentation they share is
#   removed. Blank lines and "..." comments don't count.
# - All three options use line numbers from the file itself, not from what's
#   shown. Marking a line that isn't shown is a build error.
# - If the file is in an episode's code folder (code_folder in _config.yml), this
#   episode's or another's, the <figure> gets data-path (the path inside that
#   folder) and, if any lines are marked, data-line (the first marked line in the
#   file), and data-lines (the file line number of each line shown, 0 for a gap).
#   The script in _includes/footer_custom.html uses them to link to the file in VS Code.
# - Showing a line longer than MAX_LINE_LENGTH is a build error, because the
#   reader would have to scroll sideways to see the end of it.
# - Any other file is included as-is, like include_relative.

require "cgi"
require "rouge"

module Handbook
  # Rouge's HTML formatter, with a way to get the HTML for each line separately.
  class LineFormatter < Rouge::Formatters::HTML
    def format_lines(tokens)
      token_lines(tokens).map { |line_tokens| format(line_tokens) }
    end
  end

  class ExampleTag < Liquid::Tag
    # file extension => Rouge lexer name
    LANGUAGES = {
      ".cs" => "csharp",
      ".bicep" => "bicep",
      ".yml" => "yaml",
      ".yaml" => "yaml",
      ".csproj" => "xml",
      ".esproj" => "xml",
      ".slnx" => "xml",
      ".xml" => "xml",
      ".json" => "json",
      ".ts" => "typescript",
      ".js" => "javascript",
      ".mjs" => "javascript",
      ".html" => "html",
      ".cshtml" => "html", # Rouge has no Razor lexer
      ".css" => "css",
      ".scss" => "scss",
    }.freeze

    # The longest line that fits in a code block, with tabs as wide as they are on the page.
    # The width of a tab is tab-size in _sass/custom/custom.scss.
    MAX_LINE_LENGTH = 100
    TAB_WIDTH = 2

    OPTIONS = %w[mark_lines exclude_lines lines].freeze

    # Rouge lexer name => the line that stands in for skipped lines in an excerpt
    GAP_MARKERS = {
      "csharp" => "// ...",
      "bicep" => "// ...",
      "typescript" => "// ...",
      "javascript" => "// ...",
      "scss" => "// ...",
      "yaml" => "# ...",
      "xml" => "<!-- ... -->",
      "html" => "<!-- ... -->",
      "css" => "/* ... */",
    }.freeze

    def initialize(tag_name, markup, tokens)
      super
      @markup = markup.strip
      raise SyntaxError, "The {% example %} tag needs a file path" if @markup.empty?
    end

    def render(context)
      site = context.registers[:site]
      page = context.registers[:page]

      relative_path, options = parse_markup(Liquid::Template.parse(@markup).render(context))
      full_path = resolve(site, page, relative_path)

      if (deps = site.regenerator) && page["path"]
        deps.add_dependency(site.in_source_dir(page["path"]), full_path)
      end

      source = File.read(full_path, mode: "r:bom|utf-8").rstrip
      language = LANGUAGES[File.extname(full_path).downcase]

      unless language
        unless options.empty?
          raise ArgumentError, "{% example #{relative_path} %}: #{options.keys.join(', ')} needs a file type with syntax highlighting"
        end
        return source
      end

      code, marked, first_marked_line, shown_lines = select_lines(source, language, options, relative_path)

      numbers = options.key?("lines") ? shown_lines : nil

      html = %(<figure #{figure_attributes(numbers)}#{editor_attributes(site, full_path, first_marked_line, shown_lines)}>) +
        %(<figcaption><code>#{CGI.escapeHTML(relative_path)}</code></figcaption>) +
        highlight(code, language, marked, numbers) +
        %(</figure>)

      markdown_page?(page) ? "{::nomarkdown}\n#{html}\n{:/nomarkdown}" : html
    end

    private

    # Splits 'path/to/file.cs mark_lines="1, 3-4"' into the path and a hash of options.
    def parse_markup(markup)
      path, rest = markup.strip.split(/\s+/, 2)
      options = {}
      rest.to_s.scan(/(\w+)\s*=\s*(?:"([^"]*)"|'([^']*)')/) do |key, double_quoted, single_quoted|
        unless OPTIONS.include?(key)
          raise ArgumentError, "{% example #{path} %}: unknown option '#{key}' (expected one of: #{OPTIONS.join(', ')})"
        end
        options[key] = double_quoted || single_quoted
      end
      leftover = rest.to_s.gsub(/(\w+)\s*=\s*(?:"[^"]*"|'[^']*')/, "").strip
      raise ArgumentError, "{% example #{path} %}: could not understand '#{leftover}'" unless leftover.empty?
      [path, options]
    end

    # Applies the lines and exclude_lines options. Returns the code to show, and
    # the marked lines renumbered to their positions in that code.
    def select_lines(source, language, options, path)
      source_lines = source.lines.map(&:chomp)
      line_count = source_lines.length
      spec = ->(option) { parse_line_spec(options.fetch(option, ""), line_count, path, option) }

      shown = options.key?("lines") ? spec.call("lines") : (1..line_count).to_a
      excluded = spec.call("exclude_lines")
      marked = spec.call("mark_lines")

      # Each entry is a line number from the file, or :gap where an excerpt skips lines.
      entries = []
      previous = 0
      shown.each do |number|
        entries << :gap if number > previous + 1
        entries << number
        previous = number
      end
      entries << :gap if previous < line_count
      entries -= excluded

      hidden = marked - entries
      unless hidden.empty?
        raise ArgumentError, "{% example #{path} %}: mark_lines includes #{hidden.join(', ')}, which isn't shown"
      end

      too_long = entries.grep(Integer).select { |number| width(source_lines[number - 1]) > MAX_LINE_LENGTH }
      unless too_long.empty?
        raise ArgumentError, "{% example #{path} %}: line #{too_long.join(', ')} is longer than #{MAX_LINE_LENGTH} characters"
      end

      gap = GAP_MARKERS.fetch(language, "...")
      indent = common_indent(entries.grep(Integer).map { |number| source_lines[number - 1] })
      code = entries.map { |entry| entry == :gap ? gap : source_lines[entry - 1].delete_prefix(indent) }.join("\n")
      positions = entries.each_index.select { |i| marked.include?(entries[i]) }.map { |i| i + 1 }
      [code, positions, marked.first, entries.map { |entry| entry == :gap ? 0 : entry }]
    end

    # How many characters wide a line is on the page.
    def width(line)
      line.each_char.reduce(0) { |column, char| column + (char == "\t" ? TAB_WIDTH - (column % TAB_WIDTH) : 1) }
    end

    # The leading whitespace shared by every line that isn't blank: "" if any of them isn't indented.
    # Compares the characters themselves, so a tab never matches spaces.
    def common_indent(lines)
      indents = lines.reject { |line| line.strip.empty? }.map { |line| line[/\A[ \t]*/] }
      shortest, longest = indents.minmax
      return "" if shortest.nil?
      shortest.each_char.with_index { |char, i| return shortest[0...i] if longest[i] != char }
      shortest
    end

    # The figure's class and, when it has line numbers, how wide the longest one is.
    def figure_attributes(numbers)
      return %(class="example") unless numbers

      %(class="example numbered" style="--line-number-width: #{numbers.max.to_s.length}ch")
    end

    # data-path, data-line and data-lines, for the "open in VS Code" links that
    # _includes/footer_custom.html adds when the reader has linked their local copy of the code.
    # Only for files in an episode's code folder: a copy of that is what the reader links.
    def editor_attributes(site, full_path, first_marked_line, shown_lines)
      path = full_path.delete_prefix("#{File.expand_path(site.source)}/")
      code_folder = Regexp.escape(site.config.fetch("code_folder"))
      path_in_code = path[%r{\A\d{2}-[^/]+/\d{4}-[^/]+/#{code_folder}/(.+)\z}, 1]
      return "" unless path_in_code

      attributes = %( data-path="#{CGI.escapeHTML(path_in_code)}")
      attributes += %( data-line="#{first_marked_line}") if first_marked_line
      attributes + %( data-lines="#{compact_line_list(shown_lines)}")
    end

    # The file line number of each line shown, with 0 for a "..." gap, written
    # as ranges: [0, 6, 0, 30, 31, 32, 33, 34, 0] => "0,6,0,30-34,0"
    def compact_line_list(numbers)
      runs = []
      numbers.each do |number|
        if number.positive? && runs.last && runs.last[1].positive? && number == runs.last[1] + 1
          runs.last[1] = number
        else
          runs << [number, number]
        end
      end
      runs.map { |first, last| first == last ? first.to_s : "#{first}-#{last}" }.join(",")
    end

    # "1, 5, 6,7-10" => [1, 5, 6, 7, 8, 9, 10]
    def parse_line_spec(spec, line_count, path, option)
      spec.split(",").map(&:strip).reject(&:empty?).flat_map do |part|
        unless part =~ /\A(\d+)(?:\s*-\s*(\d+))?\z/
          raise ArgumentError, "{% example #{path} %}: '#{part}' in #{option} is not a line number or range"
        end
        first = Regexp.last_match(1).to_i
        last = (Regexp.last_match(2) || first).to_i
        if first < 1 || last < first || last > line_count
          raise ArgumentError, "{% example #{path} %}: #{option} '#{part}' is out of range (file has #{line_count} lines)"
        end
        (first..last).to_a
      end.uniq.sort
    end

    # Produces the same markup as Jekyll's kramdown/Rouge code fences, so the
    # theme styles it the same way, with marked lines wrapped in <span class="hll">.
    #
    # Each line's newline goes outside its <span class="hll">, unlike Rouge's
    # HTMLLineHighlighter, which puts it inside. The theme's copy button copies
    # innerText, and a newline inside a styled span came out as a blank line.
    #
    # line_numbers has the number to show for each line, 0 for none. It's nil when
    # the example isn't numbered.
    def highlight(code, language, marked_lines, line_numbers = nil)
      lexer = Rouge::Lexer.find(language) || Rouge::Lexers::PlainText
      lines = LineFormatter.new.format_lines(lexer.lex(code)).each_with_index.map do |line, i|
        line = %(<span class="hll">#{line}</span>) if marked_lines.include?(i + 1)
        number = line_numbers ? line_numbers[i] : 0
        number.positive? ? %(<span class="line-number" data-number="#{number}"></span>#{line}) : line
      end
      %(<div class="language-#{language} highlighter-rouge"><div class="highlight"><pre class="highlight"><code>) +
        lines.join("\n") +
        %(</code></pre></div></div>)
    end

    def markdown_page?(page)
      %w[.md .markdown .mkd .mkdn].include?(File.extname(page["path"].to_s).downcase)
    end

    def resolve(site, page, relative_path)
      page_dir = File.dirname(site.in_source_dir(page["path"].to_s))
      full_path = File.expand_path(relative_path, page_dir)
      source_dir = File.expand_path(site.source)

      unless full_path.start_with?(source_dir + File::SEPARATOR)
        raise ArgumentError, "{% example #{relative_path} %} points outside the site source"
      end
      unless File.file?(full_path)
        raise IOError, "{% example %} could not find '#{relative_path}' (looked for #{full_path})"
      end

      full_path
    end
  end
end

Liquid::Template.register_tag("example", Handbook::ExampleTag)
