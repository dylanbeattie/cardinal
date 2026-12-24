# No Line of Code Over 100 Characters

Code examples on the pages scroll sideways if a line is over about 100 characters. A scan found 1,840 long lines in
the seven episodes that have code: 604 different lines, in 108 files.

A tab counts as 2 characters, as on the site.

## Changes

1. Wrap or reword each long line, and make the same change in every episode that has it.
   - Declarations: one parameter per line. Calls: one argument per line, or a named variable first.
   - Chains: a new line before each `.`. Conditions: a new line before `&&`, `||`, `?` and `:`.
   - `=>` members: `=>` goes on the next line.
   - Comments are wrapped or shortened. Razor text is wrapped only where there's already a space.
2. Update `lines`, `exclude_lines` and `mark_lines` in every `{% example %}` that shows a changed file. The excerpt
   must show the same code as before.
3. Wrap the long lines typed straight into pages (0201, 0202 and the Failure Simulator).
4. `.editorconfig`, in every episode: ReSharper's limit goes from 140 to 100.
5. `_plugins/example_tag.rb`: showing a line over 100 characters is a build error.

## Left Alone

- `.editorconfig` settings, Google Fonts URLs, the test project's `ProjectReference`, the image data in the Elements
  page, and `wwwroot/lib`. They can't sensibly be split, and no page shows them.
- The external services' code (707 lines). They aren't episodes, and no page shows their code.

## Checks

- Every episode builds and its tests pass.
- Apart from whitespace, each example shows and marks the same code as before. List and read the ones that don't.
- The site builds, and no code block on any page scrolls sideways.
