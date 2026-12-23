# Isolated browser delivery

Run the following commands from this directory. The protected workflow owns
all Cloudflare access. Never place an account ID, token or D1 ID on the command
line. Keep the named room out of the browser job.

* `node browser-deploy.mjs preflight` accepts a protected main push or
  dispatch. It reads the original Custom Domain, zone routes, database identity
  and SQLite definitions. It requires no packages and tests no write permission.
* `node browser-deploy.mjs retire` runs from the `retire-web` dispatch of
  `deploy.yml` in `labyrinth-production`. It publishes nothing. It confirms
  the Custom Domain still serves `labyrinth`, deletes only the
  `labyrinth.chrisvouga.dev/play/*` route whose script is `labyrinth-web`,
  then deletes that script. It is safe to repeat and never receives the room.
* `node browser-deploy.mjs dry-run` requires the verified positive-ID Web and
  server pair and both staged trees. It checks the upload against the release,
  runs the locked Wrangler with a dummy D1 identifier and skips image rollout.
  It cannot publish.
* `node browser-deploy.mjs deploy` requires protected main in the
  `labyrinth-production` environment of `deploy.yml`. A manual dispatch
  uses the approved reservation. A push must come from `publish-web` with
  the verified handoff digest and its own run and attempt ID. The job must supply
  the approved pair's `BUILD` and `EXPECTED_CONTENT`, the environment marker
  `LABYRINTH_ENVIRONMENT=labyrinth-production` and the three existing secrets
  `CLOUDFLARE_ACCOUNT_ID`, `CLOUDFLARE_API_TOKEN` and `LABYRINTH_D1_ID`.

Deployment repeats the checks, including the Linux container builder check.
The only D1 changes permitted are the three [additive declarations](web-schema.sql)
in an empty browser namespace. After a successful [D1 batch](https://developers.cloudflare.com/api/resources/d1/subresources/database/methods/query/)
it rereads the definitions before publishing. Stop for review if an existing
object conflicts or a table is missing on an active route.

`labyrinth` is the only Worker. Its container stays `labyrinth-rooms-room`.
The Custom Domain serves `/` and `/play`. Deployment does not create a route.
After the Worker and image succeed, it deletes a zone route for
`labyrinth.chrisvouga.dev/play/*` only when that route's script is
`labyrinth-web`, then deletes that script. Other overlapping routes stop
the deploy. A failed attempt can leave the old script in place for a retry.
Recheck the Worker list after an interrupted request.

The live deploy also receives `LABYRINTH_ROOM` so the named expedition stays
on the same Worker version. Preflight does not.

## Rollback

Roll back by deploying the previous Worker version. Keep the D1 tables,
including `web_rooms` and `web_trophies`, the Durable Object namespace and
the container application. Do not recreate `labyrinth-web`. Confirm
saved-state compatibility with the earlier browser pair before that deploy.
