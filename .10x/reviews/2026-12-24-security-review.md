# Security review, 2026-12-24
Read by the author of the change, not independently.
- No analytics and no request but for the page's own files.
- The shell writes words with textContent, never as HTML, so a name in an imported file is not markup.
- Imports keep the view's own limits on size and number. Nothing leaves the browser.
