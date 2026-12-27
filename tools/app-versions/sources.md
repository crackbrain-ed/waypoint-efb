# The sources of the version list, and what their makers say

One row for each app. A source is read only when its row allows it. Everything here was read once, on 27 Dec 2026, with a plain client name and no account.

The verdict is one of three, written exactly so: `ok` (may be read), `ok, waits for question 1` (nothing found against it, but it is a page: it waits for the owner's yes to reading pages and must not be read before), `no` (must not be read). Only a cell that is exactly `ok` lets the reader run a source.

| id | verdict | address that is read | robots.txt | terms | read on | what they say about reading by a program |
|---|---|---|---|---|---|---|
| vpilot | ok, waits for question 1 | https://vpilot.rosscarlson.dev/Download | https://vpilot.rosscarlson.dev/robots.txt (none, 404) | https://vpilot.rosscarlson.dev/vPilotEULA.txt | 2026-12-27 | The licence covers the program and its documentation and says nothing about reading the site by a program; the site has no terms of its own. |
| any2gsx | ok | https://api.github.com/repos/Fragtality/Any2GSX/contents/Installer/Payload/version.json?ref=master | https://api.github.com/robots.txt (none, 404) | https://raw.githubusercontent.com/Fragtality/Any2GSX/master/LICENSE.txt and GitHub's, below | 2026-12-27 | The project is under the MIT licence, which allows copying; GitHub allows reading through its API within its API Terms, see below. |
| gsx | no | https://www.fsdreamteam.com/couatl_liveupdate_notes.html | https://www.fsdreamteam.com/robots.txt | no terms found | 2026-12-27 | Read literally, robots.txt closes the whole site to every client ("Disallow: /"); it looks like a slip of the maker's, see below. No terms were found. |
| activeSky | ok, waits for question 1 | https://hifisimtech.com/downloads/ | https://hifisimtech.com/robots.txt | no terms found | 2026-12-27 | robots.txt closes only /wp-admin/; the site has a privacy and a cookie policy and neither speaks of reading by a program. |
| volanta | no | https://api.volanta.app/api/v1/ClientUpdate/latest.yml | https://api.volanta.app/robots.txt | https://volanta.app/terms/ and https://orbxstudios.com/eula/ | 2026-12-27 | Reading by a program is not named, but the site's materials are for "personal, non-commercial use only" and may not be copied or passed on, which a public list made every day does not fit. |
| simtoolkitpro | ok | https://api.github.com/repos/simtoolkitpro/stkp-client-releases/releases/latest | https://api.github.com/robots.txt (none, 404) | no terms found; GitHub's, below | 2026-12-27 | No terms of the maker were found and the project has no licence; GitHub allows reading through its API within its API Terms, see below. |
| fsuipc7 | ok, waits for question 1 | https://fsuipc.com/ | https://fsuipc.com/robots.txt | no terms found | 2026-12-27 | robots.txt closes only /wp-admin/; the site has no terms. |
| fsltl | ok | https://api.github.com/repos/FSLiveTrafficLiveries/FSLTL_Injector_Releases/releases/latest | https://api.github.com/robots.txt (none, 404) | https://fslivetrafficliveries.com/ (its part "Copyright"); GitHub's, below | 2026-12-27 | The maker forbids passing on the programs, models and liveries and says nothing about reading; the project has no licence; GitHub allows reading through its API within its API Terms, see below. |

## GitHub's own rules (any2gsx, simtoolkitpro, fsltl)

The three are read through GitHub's API, one request a day for each, with no account. In the daily job they carry the job's own short-lived token, which can only read; no key is kept anywhere. No download address is ever read.

Read: [Terms of Service](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service), Section H (API Terms), and [Acceptable Use Policies](https://docs.github.com/en/site-policy/acceptable-use-policies/github-acceptable-use-policies).

- Section H speaks against abuse and too frequent requests, and forbids sharing tokens to get round the limits and using the API for spam or for selling personal data. Three requests a day are none of these.
- Section 7 of the Acceptable Use Policies says that collecting information through the API is not scraping.
- The same section lists the uses that are allowed, research and archives, for information "regardless of" how it was obtained, the API included; a version list is neither, and apart from spam and selling personal data the section forbids no other use in words.
- Section 6 forbids to copy or exploit a portion of the service without GitHub's permission. It does not speak of the API.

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
