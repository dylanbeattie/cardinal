# Workshop Handbook

This repository is the online handbook for a hands-on workshop. Attendees build one application, step by step,
across a series of modules. Each module is a page that walks through the changes, and the repository holds the
complete code as it is at the end of every module.

The site is Jekyll with the Just the Docs theme. Check `_config.yml` for the site's title, URL and callouts.

In this file, `<Code>` means the workshop's code folder: the one folder that attendees create in the first module
and work in for the rest of the workshop. Its name is `code_folder` in `_config.yml`, which the plugins, the
module layout, the footer script and the offline snapshot script all read. Never write the folder's name into
any of them. The site's `title` names the offline snapshot (`<title>-handbook-YYYY-MM-DD.zip`).

## Layout

- `NNN-module-name/index.md`: one page per module. The first digit is the part of the workshop (`101`, `102`...
  then `201`, `202`...).
- `NNN-module-name/<Code>/`: the complete code **as it is at the end of that module**. Every module holds a full
  copy; no code is shared between modules.
- `NNN-module-name/_exercise-stubs/<name>/`: stub files for an exercise's starter ZIP (see Exercises).
- `_plugins/`: Ruby plugins that do the handbook's real work (see below), all in the `Handbook` Ruby module.
- `_layouts/module.html`: adds the starting and completed code download links around each module page.
- `_includes/`: the footer script (VS Code links, copy buttons, iframe sizing), Mermaid config, and
  `components/aux_nav.html` (the "Link VS Code" button).
- `.claude/plans/`: implementation plans, one per piece of work. Old plans stay as history.
- `scripts/handbook-zip.py`: builds the offline snapshot ZIP. `download/` holds published snapshots.
- `index.md`: the home page, which lists every page that has a `summary`, sorted by `nav_order`.

## Module pages

Front matter:

```yaml
---
title: "205: Module Title"
summary: "One sentence, shown on the home page contents list."
nav_order: 205
layout: module
---
```

- `nav_order` is the module number.
- A module starts from the previous module's code in `nav_order`. Override with `starting_from: <module folder>`.
- Headings are Title Case. Common sections: `## Running It`, `## Tests`, `## Shipping It`, `## Exercise: ...`.
- Callouts are kramdown attributes on their own line, then a blank line, then the text: `{: .note }`,
  `{: .talk }` (discussion point), `{: .warning }`, `{: .important }`, `{: .new }`, `{: .highlight }`.
- Shell commands go in ` ```powershell ` blocks.
- Diagrams go in ` ```mermaid ` blocks. Clicking a diagram expands it.

### Showing code: `{% example %}`

Never paste code from `<Code>/` into a page. Include it with the `example` tag (`_plugins/example_tag.rb`), so the
page always matches the code:

```liquid
{% example <Code>/src/Project/Program.cs %}
{% example <Code>/src/Project/Program.cs mark_lines="17-19" %}
{% example <Code>/src/Project/Program.cs lines="6, 30-34" mark_lines="33" %}
{% example <Code>/src/Project/Program.cs exclude_lines="6, 33" mark_lines="10, 32" %}
```

- Paths are relative to the page. Line numbers are always the file's own, not the numbers of the lines shown.
- `lines` shows an excerpt, with a "..." comment wherever lines are skipped. `exclude_lines` leaves lines out
  without a trace, such as code that needs a package the walkthrough hasn't installed yet.
- `mark_lines` is **only** for changes to an existing file: one from the previous module's snapshot (tracked files
  only), or one the page says the reader has just generated (`dotnet new`, `ng new` and so on) or copied. A file
  that's new in this module is shown with no marks. Mark every changed line, including changed imports and
  `using` directives.
- Marking a line past the end of the file, or a line that isn't shown, is a build error. When lines are added to
  or removed from a file, fix the `mark_lines`, `lines` and `exclude_lines` of every `example` that shows it, in
  every module.
- Order the walkthrough so each file exists before anything uses it, and the code builds at every step.
- Each example's `<figure>` carries `data-path` and line data, which the footer script uses to open the file in
  VS Code (Ctrl-click a line) when the reader has linked their local copy of the code.

### Downloads

- `_plugins/module_downloads.rb` zips each module's `<Code>/` folder (git-tracked files only) as
  `<module>/<module>.zip`. The layout links it as the completed code for that module and the starting code for the
  next one. Nothing to do per page; the first module starts from an empty folder.
- `{% download_zip <folder> %}` (`_plugins/download_zip_tag.rb`) returns the URL of a ZIP of any folder. Options:
  `exclude=` and `include=` (comma-separated globs), `stubs=` (a folder whose files replace or add files at the
  same paths), `name=` (the ZIP's file name) and `remove_lines_containing=` (to show an earlier stage of the code).
  A pattern or text that matches nothing is a build error.
- Only git-tracked files go in any ZIP, so new files must be committed (or at least `git add`ed) first.
- Never commit ZIP files.

## Changing the code

Because each module has a full copy of the code:

- A change introduced in module N must be made in module N **and every later module's** `<Code>/`. Grep across all
  `*/<Code>/` folders to find every copy.
- Then update every page that shows the changed file with `{% example %}`, and any prose that describes it.
- A change that belongs in a later module must not leak into earlier snapshots.
- When adding, renaming or renumbering modules, update folder names, titles, `nav_order`, the CI matrices in
  `.github/workflows/ci.yml`, and every "module NNN" reference in every page.

### Code style

- Each `<Code>/` folder has its own `.editorconfig` (and, for .NET, `global.json`), which vary from workshop to
  workshop. Read `.editorconfig` before writing code, and follow all of it, including naming rules, not just
  formatting.
- In C#: when a primary constructor parameter becomes a private field, use the field at call sites. An `if` whose
  body is one statement goes on one line with no braces: `if (thing is null) return NotFound();`. Multi-line
  bodies follow the brace style in `.editorconfig`.
- Use the current language and framework features that the workshop targets.

## Exercises

- Default: an exercise goes at the end of the module, as `## Exercise: ...` with `### Hints` (`#### Hints` when the
  exercise is a subsection). It builds something that is **not** in the module's completed code, so it stays off
  the critical path. Attendees start from their own code or from the module's completed download.
- Don't add starter ZIPs, or turn walkthrough steps into exercises, unless asked. When asked, a starter ZIP uses
  `download_zip` with `include=` (the real tests and test data), `stubs=` (a git-tracked folder under
  `<module>/_exercise-stubs/<name>/`) and `name=`, e.g.:

  ```liquid
  {% download_zip <Code>/src/WebApp include="src/app/things/*.spec.ts" stubs="_exercise-stubs/things" name="things-exercise.zip" %}
  ```

  An exercise that replaces a walkthrough step has its answer in the completed code, and the page says so.
- Check every hint against the code (build or run the tests in a scratch copy) before publishing it. A starter ZIP
  must go red with the stubs and green with the real files.

## Writing

- British English. Address the reader as "we". Short, plain sentences.
- Explain why, not only what: the reason for a design choice or a trade-off, often as a `{: .talk }` prompt.
- The handbook is a teaching walkthrough. Weigh every addition (a new project, package, tool or generator) against
  how much it distracts from the module's topic, and say what complexity it adds.
- If sample data or test users are named in the prose, keep them consistent across every module.

## Building and checking

```powershell
bundle install
bundle exec jekyll serve          # http://localhost:4000
bundle exec jekyll build          # fails on stale mark_lines, lines or ZIP patterns
python scripts/handbook-zip.py    # offline snapshot, after jekyll build
```

Build and test the code in every module you touched, from that module's `<Code>/` folder, using whatever the
workshop's stack uses (`dotnet build`, `dotnet test`, `npm ci`, `npm test -- --watch=false` and so on). CI
(`.github/workflows/ci.yml`) builds the site, and builds and tests every module's code.

Never deploy anything to test it, including to scratch cloud resources. Verify locally, then list what Dylan
should check after he deploys.

## Working conventions

- Write a plan to `.claude/plans/<descriptive-name>.md` before implementing anything non-trivial.
- Commit messages: a short summary line, prefixed with the module number when the change is about one module
  (`205: ...`).
