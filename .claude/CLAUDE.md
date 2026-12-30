# Cardinal Handbook

This repository is the handbook, video scripts and code for **Cardinal**, a video series (and NDC London workshop)
on distributed systems in .NET. Viewers build one application, a motor insurance quote comparison site, step by
step across a series of episodes, grouped into chapters. Each episode is a page that walks through the changes,
with its video script as a child page, and the repository holds the complete code as it is at the end of every
episode. `OVERVIEW.md` describes the scenario and course plan; `PROPOSAL.md` is the funding proposal. Neither is
published.

The site is Jekyll with the Just the Docs theme, built from the repository root. Check `_config.yml` for the
site's title and `exclude` list.

In this file, "module" and "episode" mean the same thing. `<Code>` means the code folder, `code/`: in every episode
and in the external services. Its name is `code_folder` in `_config.yml`, which the plugins and the module layout
read. Never write the folder's name into either of them. Code folders are excluded from the site build: the
plugins read them from the source folder.

## Layout

```
index.md                                 home page: lists every page with a `summary`, by nav_order
01-introduction/                         chapter folder: NN-chapter-name
  index.md                               chapter page
  0101-welcome-and-scenario/             episode folder: CCEE-episode-name (chapter, then episode)
    index.md                             episode page
    script.md                            the episode's video script, published as a child page
    code/                                the complete code at the end of this episode (when it has code)
    _exercise-stubs/<name>/              stub files for an exercise's starter ZIP (see Exercises)
external-services/                       "External Services" (see External Services, below)
  index.md                               summary page
  failure-simulator.md                   one page per service: <service-name>.md
  code/                                  every service, in one solution
```

- Each episode's `code/` is the complete code **as it is at the end of that episode**. Every episode holds a full
  copy; no code is shared between episodes. The external services are the exception: see External Services.
- `_plugins/`: Ruby plugins that do the handbook's real work (see below), all in the `Handbook` Ruby module.
  A page is an episode only if its path is `NN-chapter/CCEE-episode/index.md`.
- `_layouts/module.html`: adds the starting and completed code download links around each episode page.
- `.claude/plans/`: implementation plans, one per piece of work. Old plans stay as history.
- `_includes/`: `footer_custom.html` has the script for VS Code links and click-to-expand diagrams, and
  `components/aux_nav.html` adds the "Link VS Code" button. Use only block comments in the script: the theme puts
  each page on one line.
- `stats.html`: the `/stats/` page, with the word count of every episode page, script and external service. It's
  not in the navigation. `_plugins/word_count.rb` does the counting.
- `_tools/bcompare/`: a `bcompare://` link handler for Beyond Compare (`install.ps1` registers it). Under
  `jekyll serve` only, each episode page links to a folder compare of its starting and completed code.
- Not built yet (carried over from the workshop handbook this was based on): the offline
  snapshot script. Don't rely on it until it exists.

## Chapter, Episode and Script Pages

Front matter:

```yaml
# 01-introduction/index.md
---
title: "Chapter 1: Introduction"
nav_order: 1
has_children: true
---

# 01-introduction/0102-a-naive-implementation/index.md
---
title: "0102: A Naïve Implementation"
summary: "One sentence, shown on the home page contents list."
nav_order: 102
parent: "Chapter 1: Introduction"
has_children: true
---

# 01-introduction/0102-a-naive-implementation/script.md
---
title: Video Script
parent: "0102: A Naïve Implementation"
grand_parent: "Chapter 1: Introduction"
nav_order: 1
---
```

- Don't set `layout` unless a page needs something other than the theme's `default` layout, which `_config.yml`
  applies to every page. Only `index.md` (`home`) and episodes with code (`module`) set one.
- Layouts come from `defaults` in `_config.yml`: `module` for episode pages (`NN-chapter/CCEE-episode/index.md`),
  `default` for everything else. Don't set `layout` in front matter; only the home page does (`layout: home`).
  The module layout shows download links only once the episode has a `code/` folder.
- An episode's `nav_order` is its number without the leading zero (`0102` → `102`), so episodes sort across
  chapters. A chapter's `nav_order` is its chapter number. External Services is `99`, so it comes last.
- `parent` and `grand_parent` must match the titles exactly: renaming a chapter or episode means updating them.
- An episode starts from the previous episode's code in `nav_order`. Override with
  `starting_from: <chapter folder>/<episode folder>`.
- Scripts are written by Dylan, by hand. Don't write or rewrite script prose; fix only what he asks for.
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
- Examples that use `lines` show the file's own line numbers. Whole files aren't numbered.
- `mark_lines` is **only** for changes to an existing file: one from the previous episode's snapshot (tracked files
  only), or one the page says the reader has just generated (`dotnet new`, `ng new` and so on) or copied. A file
  that's new in this episode is shown with no marks. Mark every changed line, including changed imports and
  `using` directives.
- Marking a line past the end of the file, or a line that isn't shown, is a build error. When lines are added to
  or removed from a file, fix the `mark_lines`, `lines` and `exclude_lines` of every `example` that shows it, in
  every episode.
- Order the walkthrough so each file exists before anything uses it, and the code builds at every step.
- Each example's `<figure>` carries `data-path` and line data. Once the reader has clicked "Link VS Code", the
  footer script opens the file in VS Code from its file name, or at a line with Ctrl-click. This is only for code
  in episodes, not the external services.

### Downloads

- `_plugins/module_downloads.rb` zips each episode's `<Code>/` folder (git-tracked files only) as
  `<chapter>/<episode>/<episode>.zip`. The layout links it as the completed code for that episode and the starting
  code for the next one. Nothing to do per page; the first episode with code starts from an empty folder.
- `{% download_zip <folder> %}` (`_plugins/download_zip_tag.rb`) returns the URL of a ZIP of any folder. Options:
  `exclude=` and `include=` (comma-separated globs), `stubs=` (a folder whose files replace or add files at the
  same paths), `name=` (the ZIP's file name) and `remove_lines_containing=` (to show an earlier stage of the code).
  A pattern or text that matches nothing is a build error.
- Only git-tracked files go in any ZIP, so new files must be committed (or at least `git add`ed) first.
- Never commit ZIP files.

## Changing the code

Because each episode has a full copy of the code:

- A change introduced in episode N must be made in episode N **and every later episode's** `<Code>/`. Grep across
  all `*/*/<Code>/` folders to find every copy.
- Then update every page that shows the changed file with `{% example %}`, and any prose that describes it.
- A change that belongs in a later episode must not leak into earlier snapshots.
- When adding, renaming or renumbering chapters or episodes, update folder names, titles, `nav_order`, every
  `parent`/`grand_parent` that names them, any `starting_from`, the CI matrices in `.github/workflows/ci.yml`
  (once they exist), and every "episode CCEE" reference in every page and script.

## External Services

Cardinal talks to simulated external services: vehicle information, vehicle valuation, three underwriters and a
payment provider (see `OVERVIEW.md`). Each one lives **once**, in `external-services/`: a page
(`<service-name>.md`: what it does, its API, its failure modes), and a project in
`external-services/code/src/Cardinal.<Name>/` (insurers are `Cardinal.Simulators.<Name>`). They share one solution,
`Cardinal.ExternalServices.slnx`, and one test project, `tests/Cardinal.ExternalServices.Tests`.

- Services are shared by every episode and are never copied into an episode's `code/`. A change to a service
  affects every episode, so keep its API backwards compatible, or check every episode that calls it.
- External services pages are not episodes: they get no download links and aren't part of the starting-code chain.
- Every service can be made to fail on purpose (delays, 5xx, rate limits, garbage responses), controlled by
  configuration and a dashboard page. Services do this with the shared library in
  `external-services/code/src/Cardinal.FailureSimulator` (the Cardinal Failure Simulator), referenced by project
  reference, never copied.
  Each service hosts its own dashboard; there's no central one.
- The Cardinal Traffic Simulator, `external-services/code/src/Cardinal.TrafficSimulator`, isn't a service. It's a console
  app that sends simulated customers to Cardinal's website, and it works with every episode, because it goes by what's
  on the page. If a page's fields, headings or `data-` attributes change, check `Page.cs` and run it.
- The library must work in any host, including AOT: it sends JSON only through its own source-generated
  `FailureJsonContext`, never through `Results.Problem`/`Results.Json` with the host's options. Its tests run
  with the host's JSON metadata removed to check this.

### Code style

- Each `<Code>/` folder has its own `.editorconfig` (and, for .NET, `global.json`), which vary from project to
  project. Read `.editorconfig` before writing code, and follow all of it, including naming rules, not just
  formatting.
- Use the `cardinal-csharp` skill whenever you write or change C# in an episode. It has the patterns to follow for
  settings, external services, extension classes, queues and naming.
- In C#: when a primary constructor parameter becomes a private field, use the field at call sites. An `if` whose
  body is one statement goes on one line with no braces: `if (thing is null) return NotFound();`. Multi-line
  bodies follow the brace style in `.editorconfig`.
- Use the current language and framework features that the workshop targets.
- Lines of code should be no longer than 100 characters. This is to ensure we don't end up with horizontal scrolling
  on embedded code snippets. A tab counts as 2. Showing a longer line with `{% example %}` is a build error.

## Exercises

- Default: an exercise goes at the end of the episode, as `## Exercise: ...` with `### Hints` (`#### Hints` when the
  exercise is a subsection). It builds something that is **not** in the episode's completed code, so it stays off
  the critical path. Attendees start from their own code or from the episode's completed download.
- Don't add starter ZIPs, or turn walkthrough steps into exercises, unless asked. When asked, a starter ZIP uses
  `download_zip` with `include=` (the real tests and test data), `stubs=` (a git-tracked folder under
  `<episode>/_exercise-stubs/<name>/`) and `name=`, e.g.:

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
  how much it distracts from the episode's topic, and say what complexity it adds.
- The first time a walkthrough introduces a keyword, concept, pattern or library, link it to the page of the official
  documentation that explains it, such as `Channel<T>`, or "declaring" a RabbitMQ queue. Link it once, where the prose
  explains it: not in "What We'll Cover", and not again in later episodes, unless a framework has its own version of
  it (NServiceBus's outbox, for example). Check that the page, and any `#anchor`, exists.
- If sample data or test users are named in the prose, keep them consistent across every episode.

## Building and checking

```powershell
bundle install
bundle exec jekyll serve          # http://localhost:4000
bundle exec jekyll build          # fails on stale mark_lines, lines or ZIP patterns
```

Build and test the code in every episode you touched, and the external services if you touched them, from the `<Code>/` folder (`dotnet
build`, `dotnet test` and so on). CI (`.github/workflows/ci.yml`) builds the site; building and testing each
episode's code in CI is still to do.

Never deploy anything to test it, including to scratch cloud resources. Verify locally, then list what Dylan
should check after he deploys.

## Working conventions

- The public "Cardinal" GitHub project has a card for each module. When a module's title, folder or "What We'll
  Cover" list changes, update the cards with the `sync-board` skill. Never move a card: Dylan does that.
- Write a plan to `.claude/plans/<descriptive-name>.md` before implementing anything non-trivial.
- Commit messages: a short summary line, prefixed with the episode number when the change is about one episode
  (`0102: ...`).
