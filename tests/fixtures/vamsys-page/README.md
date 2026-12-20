# Invented vAMSYS pages

The shape follows the real pages as seen on 19 December 2026 (headings, controls, what is folded and what comes late);
every name, code and number is invented. When the real pages change, change these first: a reader that only passes on
pages of our own making proves nothing.

Served by `FakeBookingPages` on the fake source only, on 127.0.0.1. Their content is invented,
and they load nothing from anywhere. `--book-page` picks the case: `ok`, `signed-out`, `choose-airline`,
`booked`, `elsewhere`, `no-flight`, `two-flights`, `no-aircraft`, `two-aircraft`, `time-jumps`, `no-zone`, `no-network`,
`callsign`, `other-airline` (as `jumpseat-airline` below), `not-ready`, `refused`, `no-button`, `changed`, `silent`, `robot` (an invented robot check first),
`signed-out-later` (the form asks for a sign-in once) or `no-answer` (the route list never answers).

For reading the airline's lists: `two-pages` (a page size and a next page), `no-flights`, `list-changed` (another
list from the second read on), `very-long` (more flights than are kept), `no-from`, `no-list-zone`, `fleet-booked` and `no-times` (flights without a
time, one with the callsign of another that has one).

For the jumpseat (`jumpseat.html`, the box as seen on 20 December 2026): `elsewhere` goes the whole way; `jumpseat-none`,
`jumpseat-two`, `jumpseat-slow`, `jumpseat-charge`, `jumpseat-field`, `jumpseat-submits`, `jumpseat-booked`, `jumpseat-no-button`,
`jumpseat-there`, `jumpseat-silent`, `jumpseat-refused` (the message's look is a guess), `jumpseat-lost`, `jumpseat-no-from` and
`jumpseat-airline` (the site is open at another airline since the list was read, with the same flights and airport).

`header.html` is the real header as seen on the same day: the pilot's username at the airline, twice, beside their name. The
other words like a username in it and in the side menu are there to be left alone. On the real booking form the header was not looked at.

The one flight is XEXA to XEXB in X-EXMP (type XTWN). On the Start screen type those, and a departure time later today.

Every page carries buttons wayPoint must never press. Each click on a page is recorded by its name.

For the airline's events: `events.html` is the invented events list (two cards, then a Livewire-style "Next" that
draws the third in place) and `event.html` an event's page with its Details block. The three invented events are a
focus airport at XEXB (100 points, connected XEXA and XEXD), "Invented Horizons" at XEXD (2500 points, VATSIM only),
and a tour whose airports are written only in its description.
