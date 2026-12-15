# Liquid tag that zips up a folder of example code, and returns the ZIP's URL:
#
#   [Download Fandango.Artists.WebApp.zip]({% download_zip Fandango/src/Fandango.Artists.WebApp %})
#
# - The path is resolved relative to the directory of the page using the tag,
#   like {% example %}.
# - Only files that git tracks go in the ZIP, so node_modules, dist, bin, obj
#   and so on stay out without an exclude list.
# - Everything goes under a folder with the same name as the zipped folder, so
#   the ZIP unzips into the folder its contents came from.
# - The ZIP is built on every build, and published next to the page as
#   <folder name>.zip.
# - exclude leaves out files whose path, relative to the zipped folder, matches
#   any of the comma-separated glob patterns.
# - remove_lines_containing drops every line that contains the given text, so
#   the ZIP can hold an earlier stage of the code than the folder does:
#     {% download_zip Fandango/src/Fandango.Artists.WebApp exclude="src/app/show-remote*.ts" remove_lines_containing="ShowRemote" %}
# - include keeps only files whose path matches one of the comma-separated glob
#   patterns.
# - stubs adds every tracked file in another folder (relative to the page), at
#   the same relative path, replacing a file with the same path. With include,
#   this makes a starter ZIP for an exercise: the real tests, plus stubs to fill in.
# - name sets the ZIP's file name, instead of <folder name>.zip. The folder in
#   the ZIP still has the zipped folder's name.
#     {% download_zip Fandango/src/Fandango.Artists.WebApp include="src/app/artists/my-artists/*.spec.ts" stubs="_exercise-stubs/my-artists" name="my-artists-exercise.zip" %}
# - A pattern that matches no file, or text that matches no line, is a build
#   error, so stale options get noticed when the example code changes.

require_relative "zipper"

module Fandango
  class DownloadZipTag < Liquid::Tag
    OPTION = /(\w+)="([^"]*)"/

    def initialize(tag_name, markup, tokens)
      super
      options = markup.scan(OPTION).to_h
      unknown = options.keys - %w[exclude include stubs name remove_lines_containing]
      raise ArgumentError, "{% download_zip %} doesn't understand #{unknown.join(', ')}" unless unknown.empty?

      @relative_path = markup.gsub(OPTION, "").strip
      @exclude = patterns(options["exclude"])
      @include = patterns(options["include"])
      @stubs = options["stubs"]
      @name = options["name"]
      @remove_text = options["remove_lines_containing"]
    end

    def render(context)
      site = context.registers[:site]
      page = context.registers[:page]
      folder = resolve(site, page, @relative_path)
      files = select_files(folder)

      sources = {}
      if @stubs
        stubs_folder = resolve(site, page, @stubs)
        Zipper.tracked_files(stubs_folder).each { |file| sources[file] = File.join(stubs_folder, file) }
        files = (files | sources.keys).sort
      end

      name = @name || "#{File.basename(folder)}.zip"
      removed = 0
      url = Zipper.publish(site, folder, files, File.dirname(page["path"].to_s), name, sources) do |_file, content|
        next content unless @remove_text && content.include?(@remove_text)

        lines = content.lines
        kept = lines.reject { |line| line.include?(@remove_text) }
        removed += lines.length - kept.length
        kept.join
      end

      if @remove_text && removed.zero?
        raise IOError, "{% download_zip %} remove_lines_containing '#{@remove_text}' matches no line in #{folder}"
      end

      url
    end

    private

    def resolve(site, page, relative_path)
      page_dir = File.dirname(site.in_source_dir(page["path"].to_s))
      folder = File.expand_path(relative_path, page_dir)
      source_dir = File.expand_path(site.source)

      unless folder.start_with?(source_dir + File::SEPARATOR)
        raise ArgumentError, "{% download_zip #{relative_path} %} points outside the site source"
      end
      unless File.directory?(folder)
        raise IOError, "{% download_zip %} could not find the folder '#{relative_path}' (looked for #{folder})"
      end

      folder
    end

    def matches?(file, pattern)
      File.fnmatch?(pattern, file, File::FNM_PATHNAME)
    end

    def patterns(option)
      option.to_s.split(",").map(&:strip).reject(&:empty?)
    end

    def select_files(folder)
      files = Zipper.tracked_files(folder)
      (@exclude + @include).each do |pattern|
        unless files.any? { |file| matches?(file, pattern) }
          raise IOError, "{% download_zip %} pattern '#{pattern}' matches no file in #{folder}"
        end
      end
      files = files.select { |file| @include.any? { |pattern| matches?(file, pattern) } } unless @include.empty?
      files.reject { |file| @exclude.any? { |pattern| matches?(file, pattern) } }
    end
  end
end

Liquid::Template.register_tag("download_zip", Fandango::DownloadZipTag)
