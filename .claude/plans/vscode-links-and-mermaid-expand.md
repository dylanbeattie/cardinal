# VS Code Links and Mermaid Click-to-Expand

Port two features from the Fandango workshop handbook.

- `_includes/components/aux_nav.html`: overrides the theme's, to add a "Link VS Code" button. Needs `aux_links: {}`.
- `_includes/footer_custom.html`: the script for both features. Linking saves the reader's code folder path in a
  cookie. File names then open the file in VS Code (at the first marked line, if there is one, otherwise at the
  top), and Ctrl-clicking a line opens that line.
- The cookie is `CARDINAL_CODE_ROOT_PATH`, not Fandango's `CODE_ROOT_PATH`: cookies ignore the port, so the two
  handbooks would share it on localhost.
- `_plugins/example_tag.rb`: `data-path` comes from the resolved file, so an episode can link to code in another
  episode (0103 shows 0102's). Only episode code is linked: the reader's folder doesn't hold the external services.
- `_config.yml`: turn Mermaid on. It keeps the theme's default colours: Fandango's are for a dark site.
- `_sass/custom/custom.scss`: styles for both.
- Not ported: Fandango's iframe, footnote and copyright footer code, and its Mermaid colours.
