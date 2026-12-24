"""Keeps the text of the cards on the "Cardinal" GitHub project in step with this repository.

  python sync_board.py           show what would change, and change nothing
  python sync_board.py --apply   make those changes

Every module gets a card with its title, its "What We'll Cover" list and a link to its page. It reads
the last commit (HEAD), never uncommitted work. It never moves a card: Dylan does that. Anything
written on a card below the link is kept.
"""
import json, re, subprocess, sys

OWNER, PROJECT = "dylanbeattie", "Cardinal"
SITE = "https://handbook.cardinaldemo.net"
MODULE = re.compile(r"^(\d\d-[^/]+/(\d{4})-[^/]+)/index\.md$")
OURS = re.compile(r"\A.*?\[Read \d{4} in the handbook\]\([^)]*\)", re.S)

# For pages that don't have a "What We'll Cover" list.
SUMMARIES = {
    "0102": """\
- A tour of the Cardinal web app: ASP.NET MVC, semantic HTML, responsive CSS
- The user journey: vehicle lookup, valuation, driver details, cover, quotes, payment
- Every external call happens synchronously, inside a controller action
- The happy path: with every service online, it all works
- Where the state lives, and what happens to a request while it waits""",
}


def run(*args):
    done = subprocess.run(args, capture_output=True, encoding="utf-8")
    if done.returncode: sys.exit(f"{' '.join(args[:4])} failed:\n{done.stderr}")
    return done.stdout


def gh(*args):
    return json.loads(run("gh", "project", *args, "--format", "json"))


def modules():
    """The title and text of every module's card: {number: (title, text)}."""
    found = {}
    for path in run("git", "ls-tree", "-r", "--name-only", "HEAD").splitlines():
        if not (match := MODULE.match(path)): continue
        folder, number = match.groups()
        page = run("git", "show", f"HEAD:{path}").replace("\r\n", "\n")
        title = re.search(r'^title: "?(.*?)"?$', page, re.M).group(1)
        section = re.search(r"^## What We'll Cover\n(.*?)(?=^#|\Z)", page, re.M | re.S)
        bullets = section.group(1).strip() if section else SUMMARIES.get(number)
        if not bullets: sys.exit(f"{number} has no \"What We'll Cover\" list. Add one to SUMMARIES.")
        link = f"[Read {number} in the handbook]({SITE}/{folder}/)"
        found[number] = (title, f"{bullets}\n\n{link}")
    return dict(sorted(found.items()))


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if set(sys.argv[1:]) - {"--apply"}: sys.exit(__doc__)
    apply = "--apply" in sys.argv

    projects = gh("list", "--owner", OWNER, "--limit", "100")["projects"]
    matches = [p for p in projects if p["title"] == PROJECT]
    if len(matches) != 1: sys.exit(f"Expected one project called {PROJECT}, found {len(matches)}")
    board = str(matches[0]["number"])
    items = gh("item-list", board, "--owner", OWNER, "--limit", "500")["items"]
    cards = {i["title"][:4]: i for i in items if re.match(r"\d{4}: ", i["title"])}

    repo, changes = modules(), 0
    for number, (title, text) in repo.items():
        card = cards.get(number)
        if card is None:
            changes += 1
            print(f"{number}: new card, {title}. It has no column yet")
            if apply:
                gh("item-create", board, "--owner", OWNER, "--title", title, "--body", text)
            continue
        if card["content"]["type"] != "DraftIssue":
            print(f"{number}: skipped, because it's now an issue")
            continue
        old = card["content"].get("body", "").replace("\r\n", "\n")
        # Keep Dylan's notes: whatever follows our link, or all of it if our link isn't there.
        notes = OURS.sub("", old, count=1).strip()
        body = f"{text}\n\n{notes}" if notes else text
        if card["title"] == title and old.strip() == body: continue
        changes += 1
        print(f"{number}: update {title}")
        if apply:
            gh("item-edit", "--id", card["content"]["id"], "--title", title, "--body", body)

    for number in sorted(cards.keys() - repo.keys()):
        print(f"{number}: CHECK THIS: there's a card, but no module")
    if not changes: print("Every card matches the repo.")
    elif not apply: print("Nothing changed yet. Use --apply to do it.")


main()
