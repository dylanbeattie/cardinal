# Line Numbers on `{% example %}` Excerpts

## Context

Pages show parts of long files (e.g. `QuoteController.cs` lines 123-163), with nothing to say where in the file the
excerpt comes from. Dylan wants line numbers, on excerpts only: any example that uses `lines=`. Numbers are the
file's own. Whole-file examples don't change, and no pages need editing.

## Changes

**`_plugins/example_tag.rb`**
- In `render`, when `options.key?("lines")`, pass `shown_lines` (already returned by `select_lines`; 0 means a gap)
  to `highlight`, and add a `numbered` class to the `<figure>`.
- In `highlight`, start each numbered line with an empty `<span class="line-number" data-number="123"></span>`,
  outside any `<span class="hll">`, so the marked-line background doesn't cover the number. "..." gap lines get no
  number.
- Set `--line-number-width: <digits>ch` on the figure, from the largest number shown.
- Describe this in the header comment.

The number is drawn by CSS from the attribute, so it isn't in the page text: the theme's copy button (which uses
`innerText`) and manual selection copy only the code.

**`_sass/custom/custom.scss`**
- `figure.example.numbered div.highlighter-rouge pre.highlight`: left padding of the number width plus a 2ch space
  (specific enough to override the theme's `padding: 0`).
- `.line-number::before`: `content: attr(data-number)`, inline-block, right-aligned, muted colour,
  `user-select: none`, with a negative left margin that puts it in the padding. Using padding, not inline width,
  keeps tab stops correct for our tab-indented code.

**`.claude/CLAUDE.md`**: one sentence in "Showing code" saying that `lines` excerpts show the file's line numbers.

Also save this plan as `.claude/plans/example-line-numbers.md`, per the repo convention. Leave the existing
uncommitted changes in these files alone, and don't commit.

## Verification

1. `bundle exec jekyll build` into a scratchpad destination.
2. In the built 0102 page: the `QuoteController.cs` 123-163 excerpt is numbered 123-163, gaps are unnumbered, and
   whole-file examples such as `Program.cs` have the same HTML as before.
3. Check the single-line excerpt in the 0102 script and the `../0102-...` excerpts in the 0103 script.
4. No page currently uses `mark_lines` with `lines`, so check that combination with a temporary page in a scratch
   copy of the site.
5. View the page in a browser: alignment, tab indentation, horizontal scrolling, and that the copy button copies
   no numbers. If no browser is available to me, list these for Dylan to check.
