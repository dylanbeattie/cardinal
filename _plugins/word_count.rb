# Counts the words of prose in each document, for the /stats page.
#
# Every Markdown page gets a word_count in its page data. An episode page (the
# index.md in a folder named like 01-introduction/0102-a-naive-implementation)
# also gets a script_word_count, for the script.md beside it.
#
# Code doesn't count: fenced code blocks and Liquid tags (including
# {% example %}) are removed first, along with kramdown attribute lists such as
# {: .note }, HTML tags and comments, and link URLs.

module Handbook
  class WordCountGenerator < Jekyll::Generator
    EPISODE_PAGE = %r{\A\d{2}-[^/]+/\d{4}-[^/]+/index\.md\z}

    def generate(site)
      pages = site.pages.select { |page| page.relative_path.end_with?(".md") }
      pages.each { |page| page.data["word_count"] = count_words(page.content) }

      by_path = pages.to_h { |page| [page.relative_path, page] }
      pages.each do |page|
        next unless page.relative_path.match?(EPISODE_PAGE)

        script = by_path[page.relative_path.sub(/index\.md\z/, "script.md")]
        page.data["script_word_count"] = script ? script.data["word_count"] : 0
      end
    end

    private

    def count_words(markdown)
      text = markdown
        .gsub(/^(```|~~~).*?^\1\s*$/m, " ")   # fenced code blocks
        .gsub(/\{%.*?%\}/m, " ")               # Liquid tags
        .gsub(/\{:.*?\}/, " ")                 # kramdown attribute lists
        .gsub(/<!--.*?-->/m, " ")              # HTML comments
        .gsub(/<[^>]+>/, " ")                  # HTML tags
        .gsub(/\]\([^)]*\)/, "]")              # link URLs, keeping the link text
        .gsub(/^\[\^?[^\]]+\]:\s*\S+/, " ")    # link reference definitions
      text.scan(/[[:alnum:]][[:alnum:]'’_.\-]*/).size
    end
  end
end
