# Publishes the code for every module as one ZIP:
#
#   <module folder>/<module folder>.zip
#
# holding the module's Fandango folder: the code as it is at the end of that
# module. There's one ZIP for each version of the code, and nothing else.
#
# Tells each page where its ZIPs are, for _layouts/module.html to link to:
# - page.completed_zip: this module's own ZIP.
# - page.starting_zip: the previous module's ZIP, in nav_order, which is the
#   code this module starts from. page.starting_title is that module's title.
#   The first module has none: it starts from an empty folder.
# - A module can start from a different module's code with front matter:
#     starting_from: 110-creating-the-artists-service
#
# A module is a page whose folder has a Fandango folder in it. Each ZIP holds
# the git-tracked files, under a Fandango folder.

require_relative "zipper"

module Fandango
  class ModuleDownloads < Jekyll::Generator
    safe true
    priority :low

    def generate(site)
      modules = site.pages
        .select { |page| page.name == "index.md" && File.directory?(code_folder(site, page)) }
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
      site.in_source_dir(module_folder(page), "Fandango")
    end

    def starting_module(page, index, modules)
      name = page.data["starting_from"]
      return (index.zero? ? nil : modules[index - 1]) unless name

      modules.find { |other| module_folder(other) == name } ||
        raise(ArgumentError, "#{page.path}: starting_from '#{name}' isn't a module folder")
    end

    def publish(site, page)
      code = code_folder(site, page)
      folder = module_folder(page)
      Zipper.publish(site, code, Zipper.tracked_files(code), folder, "#{folder}.zip")
    end
  end
end
