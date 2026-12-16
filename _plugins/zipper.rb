# Shared code for the plugins that publish ZIP files of example code:
# download_zip_tag.rb and module_downloads.rb.

require "fileutils"
require "open3"
require "zip"

module Handbook
  # A static file whose source is outside the site's source folder.
  class GeneratedFile < Jekyll::StaticFile
    def initialize(site, source_path, dest_dir, name)
      super(site, site.source, dest_dir, name)
      @source_path = source_path
    end

    def path
      @source_path
    end
  end

  module Zipper
    module_function

    # The files in folder that git tracks, relative to folder, sorted. Only
    # tracked files go in a ZIP, so node_modules, dist, bin, obj and so on stay
    # out without an exclude list. With required: false, a folder with no
    # tracked files gives an empty list instead of an error.
    def tracked_files(folder, required: true)
      output, status = Open3.capture2("git", "-C", folder, "ls-files", "-z")
      raise IOError, "could not list the files in #{folder}: is it in a git repository?" unless status.success?

      files = output.split("\0").select { |file| File.file?(File.join(folder, file)) }.sort
      raise IOError, "found no tracked files in #{folder}" if required && files.empty?

      files
    end

    # Writes files from folder into a ZIP in Jekyll's cache, under a folder with
    # the same name as folder, so the ZIP unzips into the folder its contents
    # came from. A block can change each file's content. Publishes the ZIP as
    # dest_dir/name, and returns its URL. sources maps a file's path in the ZIP
    # to where to read it from, for files that aren't in folder.
    def publish(site, folder, files, dest_dir, name, sources = {})
      zip_path = File.join(site.cache_dir, "downloads", dest_dir, name)
      FileUtils.mkdir_p(File.dirname(zip_path))
      FileUtils.rm_f(zip_path)
      prefix = File.basename(folder)
      Zip::OutputStream.open(zip_path) do |zip|
        files.each do |file|
          content = File.binread(sources.fetch(file) { File.join(folder, file) })
          content = yield(file, content) if block_given?
          zip.put_next_entry("#{prefix}/#{file}")
          zip.write(content)
        end
      end

      unless site.static_files.any? { |f| f.is_a?(GeneratedFile) && f.path == zip_path }
        site.static_files << GeneratedFile.new(site, zip_path, dest_dir, name)
      end

      "#{site.baseurl}/#{dest_dir}/#{name}"
    end
  end
end
