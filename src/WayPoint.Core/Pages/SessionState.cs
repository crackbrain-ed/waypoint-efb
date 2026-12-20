namespace WayPoint.Core.Pages;

/// <summary>Whether the pilot is signed in to a site, as far as a look at its page can tell.</summary>
public enum SessionState { Checking, SignedIn, SignedOut, CantTell }

/// <summary>Signs both page scripts look for.</summary>
public static class PageSigns
{
    /// <summary>
    /// A visible challenge widget that is not solved yet, as a JavaScript function <c>robot()</c>. Of a response field only
    /// whether it holds something leaves the page. Unproven on the real sites.
    /// </summary>
    public const string Robot = """
          var robot = function () {
            // Cloudflare's managed challenge: a whole page of its own before the site's.
            if (/^\s*just a moment/i.test(document.title || '') || document.querySelector('#challenge-form, #challenge-stage, iframe[src*="challenges.cloudflare.com"]')) {
              var passed = Array.prototype.some.call(document.querySelectorAll('[name="cf-turnstile-response"]'), function (r) { return !!r.value; });
              if (!passed) return true;
            }
            var solved = Array.prototype.some.call(
              document.querySelectorAll('[name="cf-turnstile-response"], [name="h-captcha-response"], [name="g-recaptcha-response"]'),
              function (r) { return !r.closest('.grecaptcha-badge') && !!r.value; });
            if (solved) return false;
            var widgets = document.querySelectorAll('.cf-turnstile, [id^="cf-chl-widget"], #challenge-form, #challenge-stage, '
              + '.h-captcha, .g-recaptcha, iframe[src*="challenges.cloudflare.com"], iframe[src*="hcaptcha.com"], iframe[src*="/recaptcha/"]');
            return Array.prototype.some.call(widgets, function (el) {
              if (el.getAttribute('data-size') === 'invisible' || el.closest('.grecaptcha-badge')
                || (el.getAttribute('src') || '').indexOf('size=invisible') >= 0) return false;
              var box = el.getBoundingClientRect();
              return box.width >= 30 && box.height >= 30 && window.getComputedStyle(el).visibility !== 'hidden';
            });
          };

        """;

    /// <summary>
    /// The pilot's username at the airline the page is open for, as a JavaScript function <c>pilot()</c>; null when it can't be read for
    /// sure. Every airline of the site has the same addresses, so nothing else tells them apart. It stands in the header twice,
    /// for wide and for narrow windows, one of them always hidden. The pilot's own name beside it is never read. As seen on
    /// 20 December 2026: the one place to change when the header changes.
    /// </summary>
    public const string Pilot = """
          var pilot = function () {
            var pairs = Array.prototype.map.call(document.querySelectorAll('header.app-header button.nav-link'), function (b) {
              return Array.prototype.map.call(b.querySelectorAll('span.text-xs'), function (s) { return String(s.textContent || '').trim().split(/\s+/)[0]; });
            }).filter(function (words) { return words.length === 2; });
            var name = pairs.length === 1 && pairs[0][0] === pairs[0][1] ? pairs[0][0] : '';
            return username(name) ? name : null;
          };
          var username = function (name) { return /^[A-Za-z]+[0-9]+$/.test(name) && name.length <= 20; };

        """;

    /// <summary>
    /// vAMSYS's "Virtual Airline Changed" page, as a JavaScript function <c>airlineChanged()</c>: the airline was switched in
    /// another window. Known by its heading or title on any address; never a sign-in. As seen on 20 December 2026.
    /// </summary>
    public const string Changed = """
          var airlineChanged = function () {
            if (signIn()) return false;
            var says = function (text) {
              var t = String(text || '').replace(/\s+/g, ' ').trim().toLowerCase();
              return t === 'virtual airline changed' || t === 'you have changed virtual airlines';
            };
            return says(document.title) || Array.prototype.some.call(document.querySelectorAll('h1, h2, h3'), function (h) { return says(h.textContent); });
          };

        """;

    /// <summary>
    /// A sign-in step on the page, as a JavaScript function <c>signIn()</c>: a password field, a one-time code (by its
    /// autocomplete, or a numeric field named for a code), or an email-only first step. Only whether there is one leaves the page.
    /// </summary>
    public const string SignIn = """
          var signIn = function () {
            if (document.querySelector('input[type=password], input[autocomplete="one-time-code"]')) return true;
            var shown = function (el) { var b = el.getBoundingClientRect(); return b.width > 0 && b.height > 0; };
            var named = function (el) {
              return [el.name, el.id, el.getAttribute('autocomplete'), el.getAttribute('placeholder'), el.getAttribute('aria-label')].join(' ');
            };
            var typed = Array.prototype.filter.call(document.querySelectorAll('input'), function (el) {
              return ['hidden', 'submit', 'button', 'checkbox', 'radio', 'image', 'reset', 'file'].indexOf(String(el.type).toLowerCase()) < 0 && shown(el);
            });
            var code = typed.some(function (el) {
              var numeric = el.getAttribute('inputmode') === 'numeric' || el.type === 'tel' || el.type === 'number' || /[0-9]|\\d/.test(el.getAttribute('pattern') || '');
              return numeric && /code|otp|totp|2fa|two.?factor|verif|token/i.test(named(el));
            });
            if (code) return true;
            // The first step of a sign-in that asks for the email alone.
            return typed.length === 1 && (typed[0].type === 'email' || /e-?mail|username/i.test(named(typed[0])));
          };

        """;
}
