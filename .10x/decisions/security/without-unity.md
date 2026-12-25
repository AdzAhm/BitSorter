# Checked
See [the review](../../reviews/2026-12-24-security-review.md).

## The download (2026-12-24)
Another site or program on the computer reaching its port was the risk. It listens on 127.0.0.1 only; every path starts with 128 random
bits made at each start; a wrong Host or Origin is refused, as is a second page. `nat.mjs`-style requests were tried by hand: no key,
wrong host and another origin are 403, no origin on the socket is 400. The key is on the browser's command line, so another program of
the same user could read it; such a program could read the save itself. Reviewed by the author, not independently.
