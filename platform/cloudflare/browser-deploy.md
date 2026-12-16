# Isolated browser delivery

Run the following commands from this directory. The protected workflow owns
all Cloudflare access. Never place an account ID, token or D1 ID on the command
line. Keep the named desktop room out of the browser job.

* `node browser-deploy.mjs preflight` accepts a protected main push or
  dispatch. It reads the original Custom Domain, zone routes, database identity
  and SQLite definitions. It requires no packages and tests no write permission.
* `node browser-deploy.mjs dry-run` requires the verified positive-ID Web and
  server pair and both staged trees. It checks the upload against the release,
  runs the locked Wrangler with a dummy D1 identifier and skips image rollout.
  It cannot publish.
* `node browser-deploy.mjs deploy` requires a protected main dispatch from
  `deploy.yml` in the `labyrinth-production` environment. The job must supply
  the approved pair's `BUILD` and `EXPECTED_CONTENT`, the environment marker
  `LABYRINTH_ENVIRONMENT=labyrinth-production` and the three existing secrets
  `CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_API_TOKEN` and `LABYRINTH_D1_ID`.

Deployment repeats the checks, including the Linux container builder check.
The only D1 changes permitted are the three [additive declarations](web-schema.sql)
in an empty browser namespace. After a successful [D1 batch](https://developers.cloudflare.com/api/resources/d1/subresources/database/methods/query/)
it rereads the definitions before publishing. Stop for review if an existing
object conflicts or a table is missing on an active route.

The browser Worker is `labyrinth-web` and its container is `labyrinth-web-rooms`.
The original Custom Domain stays attached to `labyrinth`. Cloudflare gives
[the matching route precedence](https://developers.cloudflare.com/workers/configuration/routing/routes/).
Initial activation requires [Workers Routes Write](https://developers.cloudflare.com/api/resources/workers/subresources/routes/methods/create/)
for that zone in addition to Worker, image and D1 permissions. A failed first
activation may leave an isolated Worker and tables available for a retry.
Recheck route ownership after an interrupted request.

## Rollback

For an approved first-launch rollback, verify the exact zone, pattern
`labyrinth.chrisvouga.dev/play/*` and script `labyrinth-web` before removing
that route alone. The original Custom Domain resumes handling the prefix.
Keep the Worker, image, Durable Object namespace, database tables and indexes
for returning players. A later deployment to an already routed Worker updates
that service immediately. For a version rollback, verify saved-state
compatibility with the earlier browser pair first.
