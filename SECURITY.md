# Repository security

This game repository is public. Keep API secrets, Apple signing keys, player saves,
internal planning and dashboard output out of it. The release dashboard is stored
and published through its separate owner-private Site repository.

The Unity application currently requires no private API key. A secret embedded in
a Unity player or browser JavaScript can be extracted; use a trusted server for any
future operation requiring confidential credentials or authoritative paid balances.

Before committing, run:

```sh
node tools/security/verify-secret-check.cjs
node tools/security/check-secrets.cjs --worktree
node tools/security/check-secrets.cjs --staged
```

Local Git hooks use the same checks. Enable them with
`git config core.hooksPath .githooks` and ensure Node.js is on PATH.
The hooks are enabled in this checkout; a new clone must enable them again.
Pre-push also inspects reachable local history for recognized secret patterns.
The checker reports paths, line numbers and rule names, never secret values.
It is a limited prevention aid, not a proof that arbitrary secrets are absent.
Ignored files can still be force-added, and local hooks can be bypassed.

Enable GitHub secret scanning / push protection where available. If a real secret
was committed, revoke or rotate it first; adding `.gitignore` does not remove it
from history. Coordinate any history rewrite separately with collaborators.

Do not post actual keys, purchase receipts or personal todo records in issues.
