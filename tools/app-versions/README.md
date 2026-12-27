# The list of the newest versions

wayPoint compares the apps on the pilot's PC with one public list, `app-versions.json`. `.github/workflows/app-versions.yml` makes it once a day and puts it on the branch `app-versions`:

`https://raw.githubusercontent.com/crackbrain-ed/waypoint-efb/app-versions/app-versions.json`

The list holds an id for each app, its newest version, and the versions seen lately with the day each was first seen. Nothing else.

| File | What it is |
|---|---|
| `read.mjs` | The reader: asks each source once and makes the new list from the old one |
| `sources.md` | What each maker says about reading by a program. Only a row with `ok` lets a source be read |
| `fixtures/` | One saved answer for each source |
| `read.test.mjs`, `workflow.test.mjs` | The tests of the reader and of the daily run. They touch no network |

## Switching the daily run on

The branch `app-versions` is the switch. While it does not exist, every run ends green with one line and does nothing. The job never makes the branch itself.

It is made once, by hand, by the coordinating session, when the workflow is on `main` (GitHub runs a schedule only from there). In Git Bash, in any clone of the project; no file and no branch of the clone changes, and the commit carries the project's own address, never the one of this PC:

```bash
readme=$(git hash-object -w --stdin <<'END'
app-versions.json is the list of the newest versions, which wayPoint reads.
An action writes it once a day (.github/workflows/app-versions.yml on main). Don't change it by hand.
END
)
tree=$(printf '100644 blob %s\tREADME.md\n' "$readme" | git mktree)
commit=$(git -c user.name=crackbrain-ed -c user.email=crackbrain-ed@users.noreply.github.com commit-tree "$tree" -m "The branch of the version list")
git push https://github.com/crackbrain-ed/waypoint-efb "$commit:refs/heads/app-versions"
```

From then on the job is on. The next run finds the branch without a list and makes the first one. To switch the job off, disable the workflow on GitHub under Actions; to take the list away too, delete the branch.

## How the daily run works

- The first job reads the old list from the branch, tests the reader of `dev` and runs it. It can write nothing. The reader gets the job's own short-lived token, which can only read; no key is kept anywhere.
- The second job can write, so it runs no file of the repository. It checks the list again with its own rules and puts it on the branch as one commit, never by force. If the branch changed meanwhile, the run fails and nothing is written.
- A branch without `app-versions.json` is a first run: every version counts as seen today. A list that can't be fetched or is broken is a failed run, and the old list stays.
- A source that failed keeps its version and days. The run stays green and opens one issue, "App versions: {id} could not be read", unless that issue is already open. Close it by hand when the source works again.

## Is the list still made?

**The list must be younger than 3 days** (`made` in the file). The publishing session looks at this with every release. If it is older, look at the runs under Actions: a scheduled workflow is switched off by GitHub after 60 days without activity in the repository, and is switched on again there by hand. After 14 days without a new list wayPoint says nothing about newer versions.

## Running it by hand

- On GitHub: Actions, "App versions", "Run workflow", on `main`. Runs go one after the other, and a second run on the same day changes nothing when no version is new.
- On a PC, without any effect on the branch. This asks the real sources:

  ```
  node tools/app-versions/read.mjs --out new.json --first-run
  node tools/app-versions/read.mjs --out new.json --old old.json
  ```

- The tests: `node --test tools/app-versions/read.test.mjs tools/app-versions/workflow.test.mjs`. On Windows they need Git for Windows, whose bash runs the workflow's scripts.

## Adding an app

An app is in the list only when all three are true:

1. Its installed version was read on a real installation.
2. Its newest version stands in a steady public place.
3. Its maker's terms were read and don't forbid reading by a program.

Then, in one small pull request into `dev`:

1. A row in `sources.md` with the exact address and the verdict.
2. An entry in `SOURCES` of `read.mjs`, with the id the app has in `known-apps.json`. It asks `api.github.com` alone: a source on another host needs more than an entry, and pages wait for the owner's yes.
3. The saved answer in `fixtures/`, cut to the part that matters, and its cases in `read.test.mjs`.
4. The id in `IDS` of the workflow, in the step that opens issues. A test fails while the two differ.

The reader runs from `dev`, so the app is in the list from the next day on. The workflow runs from `main`: until the next release a failure of the new source opens no issue.

## Repairing a source

The issue names the id and one reason:

| Reason | What happened |
|---|---|
| `notReached` | No answer within 20 s, or an answer that says no |
| `redirect` | The address leads elsewhere. It is never followed: find the new address and read its terms again |
| `tooLarge` | More than 512 KiB |
| `noVersion` | The answer has another shape, or the newest release is a draft or a pre-release |
| `misfit` | There is a version, but it doesn't look as `fits` says |

A single `notReached` is often gone the next day. Otherwise change the entry in `read.mjs` and the saved answer in a pull request into `dev`. It works from the next daily run on, without a release.

A source that stays broken for 14 days is taken out in the same way: its entry in `read.mjs`, its saved answer and its id in the workflow. wayPoint then says nothing about that app.
