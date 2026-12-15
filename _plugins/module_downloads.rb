# Publishes the code for every episode as one ZIP:
#
#   <chapter folder>/<episode folder>/<episode folder>.zip
#
# holding the episode's code folder (code_folder in _config.yml): the code as it
# is at the end of that episode. There's one ZIP for each version of the code, and nothing else.
#
# Tells each page where its ZIPs are, for _layouts/module.html to link to:
# - page.completed_zip: this module's own ZIP.
# - page.starting_zip: the previous module's ZIP, in nav_order, which is the
#   code this episode starts from. page.starting_title is that episode's title.
#   The first episode has none: it starts from an empty folder.
# - An episode can start from a different episode's code with front matter:
#     starting_from: 01-introduction/0102-a-naive-implementation
#
# An episode is a page at <NN-chapter>/<NNNN-episode>/index.md whose folder has
# a code folder in it. Pages elsewhere, such as the external services, are never
# episodes. Each ZIP holds the git-tracked files, under the code folder's name.

require_relative "zipper"

module Handbook
  class ModuleDownloads < Jekyll::Generator
    safe true
    priority :low

    EPISODE_PAGE = %r{\A\d{2}-[^/]+/\d{4}-[^/]+/index\.md\z}

    def generate(site)
      modules = site.pages
        .select { |page| page.relative_path.match?(EPISODE_PAGE) && File.directory?(code_folder(site, page)) }
        .sort_by { |page| page.data["nav_order"].to_i }

      urls = modules.to_h { |page| [page, publish(site, page)] }

      modules.each_with_index do |page, index|
        page.data["completed_zip"] = urls[page]

        start = starting_module(page, index, modules)
        next unless start

        page.data["starting_zip"] = urls[start]
        page.data["starting_title"] = start.data["title"]
      end
    end

    private

    def module_folder(page)
      File.dirname(page.path)
    end

    def code_folder(site, page)
      site.in_source_dir(module_folder(page), site.config.fetch("code_folder"))
    end

    def starting_module(page, index, modules)
      name = page.data["starting_from"]
      return (index.zero? ? nil : modules[index - 1]) unless name

      modules.find { |other| module_folder(other) == name } ||
        raise(ArgumentError, "#{page.path}: starting_from '#{name}' isn't an episode folder")
    end

    def publish(site, page)
      code = code_folder(site, page)
      folder = module_folder(page)
      Zipper.publish(site, code, Zipper.tracked_files(code), folder, "#{File.basename(folder)}.zip")
    end
  end
end
