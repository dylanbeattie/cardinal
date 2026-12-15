# Counts the words of prose in each module page, for the /stats page.
#
# Module pages are the index.md in a folder named like 101-dotnet-new-web. Each
# one gets a word_count in its page data. Code doesn't count: fenced code
# blocks and Liquid tags (including {% example %}) are removed first, along with
# kramdown attribute lists such as {: .note }, HTML tags and link URLs.

module Fandango
  class WordCountGenerator < Jekyll::Generator
    MODULE_PAGE = %r{\A\d{3}-[^/]+/index\.md\z}

    def generate(site)
      site.pages.each do |page|
        next unless page.relative_path.match?(MODULE_PAGE)

        page.data["word_count"] = count_words(page.content)
      end
    end

    private

    def count_words(markdown)
      text = markdown
        .gsub(/^(```|~~~).*?^\1\s*$/m, " ")   # fenced code blocks
        .gsub(/\{%.*?%\}/m, " ")               # Liquid tags
        .gsub(/\{:.*?\}/, " ")                 # kramdown attribute lists
        .gsub(/<[^>]+>/, " ")                  # HTML tags
        .gsub(/\]\([^)]*\)/, "]")              # link URLs, keeping the link text
        .gsub(/^\[\^?[^\]]+\]:\s*\S+/, " ")    # link reference definitions
      text.scan(/[[:alnum:]][[:alnum:]'’_.\-]*/).size
    end
  end
end
