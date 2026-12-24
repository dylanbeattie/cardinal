---
name: sync-board
description: Update the text of the cards on the public "Cardinal" GitHub project - each module's title, bullet-point summary and handbook link - to match this repository. Use when Dylan asks to sync, update or check the board or its cards, or after a module is added, renamed or renumbered, or its "What We'll Cover" list changes. It never moves cards between columns.
---

# Sync the Board

The board is https://github.com/users/dylanbeattie/projects/1. It's public, so anybody can read it.

**Never move a card.** Dylan does that by hand. Don't suggest moves either, unless Dylan asks.

Each card has the module's title, the bullets from "What We'll Cover" on its page, and a link to that page on
https://handbook.cardinaldemo.net. To update them:

1. Run `python .claude/skills/sync-board/sync_board.py`. It only shows what would change.
2. Run it again with `--apply`, then tell Dylan which cards changed.

- It reads the last commit, so commit first. Links only work once the page has been pushed and published.
- Pages with no "What We'll Cover" list, such as 0102, have their bullets in `SUMMARIES`, in the script.
- Dylan's own notes on a card are safe if they're below the link. Text above the link is replaced.
- New cards have no column, so tell Dylan to put them in one.
- "CHECK THIS" means there's a card for a module that isn't in the repo. Ask; don't delete it.

If GitHub says a permission is missing, Dylan needs to run `gh auth refresh -s project`.
