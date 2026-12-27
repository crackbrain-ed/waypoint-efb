# The sources of the version list, and what their makers say

One row for each app. A source is read only when its row allows it. Everything here was read once, on 27 Dec 2026, with a plain client name and no account.

The verdict is one of three, written exactly so: `ok` (may be read), `ok, waits for question 1` (nothing found against it, but it is a page and must not be read until the owner has said yes to reading pages), `no` (must not be read). Only a cell that is exactly `ok` lets the reader run a source.

| id | verdict | address that is read | robots.txt | terms | read on | what they say about reading by a program |
|---|---|---|---|---|---|---|
| vpilot | ok, waits for question 1 | https://vpilot.rosscarlson.dev/Download | https://vpilot.rosscarlson.dev/robots.txt (none, 404) | https://vpilot.rosscarlson.dev/vPilotEULA.txt | 2026-12-27 | The licence covers the program and its documentation and says nothing about reading the site by a program; the site has no terms of its own. |
| any2gsx | ok | https://raw.githubusercontent.com/Fragtality/Any2GSX/refs/heads/master/Installer/Payload/version.json | https://raw.githubusercontent.com/robots.txt (none, 404) | https://raw.githubusercontent.com/Fragtality/Any2GSX/master/LICENSE.txt and GitHub's, below | 2026-12-27 | The project is under the MIT licence, which allows copying; GitHub's rules do not forbid it in words, see the doubt below. |
| gsx | no | https://www.fsdreamteam.com/couatl_liveupdate_notes.html | https://www.fsdreamteam.com/robots.txt | no terms found | 2026-12-27 | Read literally, robots.txt closes the whole site to every client ("Disallow: /"); it looks like a slip of the maker's, see below. No terms were found. |
| activeSky | ok, waits for question 1 | https://hifisimtech.com/downloads/ | https://hifisimtech.com/robots.txt | no terms found | 2026-12-27 | robots.txt closes only /wp-admin/; the site has a privacy and a cookie policy and neither speaks of reading by a program. |
| volanta | no | https://api.volanta.app/api/v1/ClientUpdate/latest.yml | https://api.volanta.app/robots.txt | https://volanta.app/terms/ and https://orbxstudios.com/eula/ | 2026-12-27 | Reading by a program is not named, but the site's materials are for "personal, non-commercial use only" and may not be copied or passed on, which a public list made every day does not fit. |
| simtoolkitpro | ok | https://github.com/simtoolkitpro/stkp-client-releases/releases/latest | https://github.com/robots.txt | no terms found; GitHub's, below | 2026-12-27 | robots.txt leaves this address open; the maker has no terms and the project no licence; GitHub's rules do not forbid it in words, see the doubt below. |
| fsuipc7 | ok, waits for question 1 | https://fsuipc.com/ | https://fsuipc.com/robots.txt | no terms found | 2026-12-27 | robots.txt closes only /wp-admin/; the site has no terms. |
| fsltl | ok | https://github.com/FSLiveTrafficLiveries/FSLTL_Injector_Releases/releases/latest | https://github.com/robots.txt | https://fslivetrafficliveries.com/ (its part "Copyright"); GitHub's, below | 2026-12-27 | robots.txt leaves this address open; the maker forbids passing on the programs, models and liveries and says nothing about reading; the project has no licence; GitHub's rules as above. |

## GitHub's own rules (any2gsx, simtoolkitpro, fsltl)

Read: [Terms of Service](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service) and [Acceptable Use Policies](https://docs.github.com/en/site-policy/acceptable-use-policies/github-acceptable-use-policies).

- They forbid excessive automated bulk activity, spam and the misuse of personal data. Three requests a day are none of these.
- **The doubt:** section 7 of the Acceptable Use Policies counts any automated extraction as scraping, and names two uses of such information that are allowed: research and archives. A version list is neither. The section does not say that every other use is forbidden, so the verdict is `ok`. Section 6 also forbids to copy or exploit a portion of the service without permission. Someone who reads these more strictly has to change all three rows to `no`.
- The head of github.com's robots.txt asks whoever wants to crawl GitHub to contact them first. The reader follows no links and asks for one known address for each project.

**Closed by github.com's robots.txt for a general client:** `/*/*/download/*` and `/*/raw/`. So:

- The one hop to SimToolkitPro's `latest.yml` that the plan allows (L2.3) is not used: both of its addresses (`/releases/download/...` and `/releases/latest/download/...`) are closed. It is not needed either: the latest release leads to the tag `v1.3.6`, which holds the version.
- Any2GSX's file is read from raw.githubusercontent.com only, never through `github.com/.../raw/...`.

## GSX's robots.txt

In the file a line break is missing: `Disallow: /binaries/` and `User-agent: Amazonbot` stand on one line. So no group for Amazonbot begins there, and the `Disallow: /` on the next line belongs to the group for every client. Read literally, the whole site is closed. It was most likely meant for Amazonbot alone, but what the file says counts: `no`. Asking the maker would settle it.

## Where terms were looked for

- **vpilot:** the pages Home, Download, Features and Documentation with their footers, and the home page of rosscarlson.dev. The licence is linked from Documentation. `/terms`, `/tos`, `/legal`, `/privacy` and `/license` do not exist.
- **gsx:** the home page, the page of GSX Pro, the notes and the questions and answers, with their footers (a copyright line alone), and a search of the site. These pages were read before the fault in robots.txt was seen; nothing more of the site is read. The forum answers a plain client with a check for bots (403), which was not passed; whether its own rules say something is not known. The licence that comes with the program was not read.
- **activeSky:** the forum's own terms (https://forums.hifisimtech.com/help/terms/), which cover the forum service and do not name reading by a program; the home page, Downloads, the page of Active Sky FS, the privacy policy, the cookie policy, and a search of the site. The privacy policy names a licence agreement for the program. Its text was not found on the site, so it was not read.
- **volanta:** the terms lead on to the licence of its owner Orbx, which speaks of the program alone. robots.txt allows a general client everything, closes the site to a list of named crawlers and reserves the content against the training of AI models.
- **simtoolkitpro:** the home page, Help and Privacy, with their footers. The site has no robots.txt: that address gives a page of the site. The project on GitHub has no licence and an empty readme.
- **fsuipc7:** the home page, About, Download, FSUIPC7, Support and Third party, with their footers, and the site map. The licence that comes with the program was not read.
- **fsltl:** the home page, Installation, User guide, Support, Installer, Donate and Privacy policy, and the site map. The project on GitHub has a readme and no licence.
