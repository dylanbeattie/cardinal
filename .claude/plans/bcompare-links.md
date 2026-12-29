# Beyond Compare Links on Episode Pages

Dylan wants a link at the top of each episode page that opens Beyond Compare on two folders: the code the
episode starts from, and the code as it is at the end. It is for his own use while writing, so it only shows
when the site is served locally.

## The URL Handler

`_tools/bcompare/` (Jekyll ignores folders that start with `_`):

- `bcompare-url.ps1`: takes `bcompare://compare?left=<path>&right=<path>`, with both paths URL-encoded. It
  checks that each one is an existing folder on a lettered drive, then starts Beyond Compare with the two
  folders and a filter that hides `bin`, `obj`, `.vs` and `node_modules`. Nothing else from the URL reaches
  the command line. Errors show in a message box, because the handler runs with no window. `-DryRun` prints
  what it would run, for testing.
- `install.ps1`: registers the `bcompare` protocol for the current user
  (`HKCU\Software\Classes\bcompare`), pointing at the script where it is. `-Uninstall` removes it.

## The Link

- `_plugins/module_downloads.rb` already knows which episode each one starts from. When `site.config["serving"]`
  is true (only `jekyll serve` sets it), it sets `page.compare_url` from the two code folders under
  `site.source`, so the paths are those of whichever working copy is being served.
- `_layouts/module.html` shows the link in the starting code box when `page.compare_url` is set.
- `jekyll build`, and so CI and the published site, never get the link.
- The first episode with code has nothing to compare with, and gets no link.

## Checks

- `jekyll build`: no `bcompare://` anywhere in the output.
- `jekyll serve` on another port and destination: the link is on an episode page, with the right folders.
- The handler with `-DryRun`: a good URL, a missing folder, a path that is not a folder on a lettered drive,
  and a URL with the wrong scheme.
