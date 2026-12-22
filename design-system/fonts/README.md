# The typeface in the tablet

Geist and Geist Mono, version 1.10.0, unchanged, from their makers' own repository: https://github.com/vercel/geist-font. Copyright 2026 The Geist Project Authors, under the SIL Open Font License 1.1 (`OFL.txt`).

Taken from https://github.com/vercel/geist-font/releases/download/v1.10.0/geist-font-v1.10.0.zip, SHA-256 `d1d0044f445342e257e83689207d38c0ebb027906b37f353d31ffb773af13232`.

Only the tablet's version of the page loads them, because its browser has none of the PC's fonts: the `@font-face` rules are in `src/web/tablet/tablet.css`. There are the three weights the page uses (400, 500, 600), each as WOFF2, which is asked for first, and as TTF. When the page needs another weight or a newer version, put its files here with their checksums.

| File | SHA-256 |
|---|---|
| `Geist-Medium.ttf` | `a611cc6c46d5d4276a0a48eaa74515770ef05370ed532110a3e555e1840fdc05` |
| `Geist-Regular.ttf` | `bcfc822b25d278866568521de92385dc99b40bd2c3e99db954683d54bf600e70` |
| `Geist-SemiBold.ttf` | `a79334bea16e53922ead1025dc56417df7a01870f07727189f85c57a7ecd8fd1` |
| `GeistMono-Medium.ttf` | `dabddae108229b0e8e7602d27039bd86dd44ac051f920d76d71143399562e3b0` |
| `GeistMono-Regular.ttf` | `73abdbd4a4ec5fbe687fe01a6dd4e6113d8586cf70fa8b1649c954241db5a880` |
| `GeistMono-SemiBold.ttf` | `f061eca506048a12d272697e1f0d8e30a249d0b79a5f444ac542c8a69d4ca885` |
| `Geist-Medium.woff2` | `da21ed62b9e20289afbd1431aed040f7235a77bb06e1b17a52664dc696280439` |
| `Geist-Regular.woff2` | `67134cb0365180315035d6495c16472aba5131a1199d45f3a269145212bf046e` |
| `Geist-SemiBold.woff2` | `8f6d7e7ed5edd4ef2d58ca0cfa78f028da3a1ae2f401e5a6654bcb5cd3e50adb` |
| `GeistMono-Medium.woff2` | `4698ccdcc393ba1c6304e7a9ff8d9ffaf892dfafdcec59ec6e765fde1a5524d0` |
| `GeistMono-Regular.woff2` | `411d3d78ef97cd251ee6ea3a1d3d73466a903b75a8eb92a927cfeca1b29e76e2` |
| `GeistMono-SemiBold.woff2` | `9aa8ff85c2d776f81e405449e47f5eb5cf3197a50230a96cfae09915bb97d884` |
| `OFL.txt` | `021caa749f89fecd7c2e40a50499de29e84d2bc19251659b47d499c2fbfffc17` |
