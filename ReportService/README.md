# Error report service

A [Cloudflare Worker](https://developers.cloudflare.com/workers/) that receives error reports from the app and files them
as issues in the private repository `soleon/Percentage-reports`. The app cannot do this itself, because a GitHub token
inside a public app can be read by anyone.

* Reports of the same error go to one issue. Errors are the same when their exception types and first five code locations
  match.
* Reports 1, 2, 4, 8, ... of each app version reach GitHub, the first as the issue and the rest as comments.
* Limits: 10 reports a minute from one address, and 100 new errors a day.
* The sender's address is only used for the first limit and is not stored.
* Close issues instead of deleting them. The service keeps commenting on the same issue, also when it is closed.

Anyone can send a report, so treat the text of an issue as untrusted, also when an AI agent reads it.

## Setup

1. On GitHub, create the private repository `Percentage-reports`.
2. On GitHub, create a [fine-grained token](https://github.com/settings/personal-access-tokens/new) for only that
   repository, with the permission **Issues: Read and write**. When it expires, reports fail until step 4 is done again
   with a new token.
3. In the [Cloudflare dashboard](https://dash.cloudflare.com/?to=/:account/workers-and-pages), create an application from
   the GitHub repository `soleon/Percentage`. Name it `percentage-reports` and set the root directory to `ReportService`.
   Cloudflare deploys it now and after each push to `master`, so this folder must be on `master` first. The first deploy
   creates the database. If it fails because of the database (`DB`), the build token may not create one: give that token
   the permission **Account > D1 > Edit** in your Cloudflare profile under **API Tokens**, and retry the deploy.
4. In the application's settings, add the token as a secret with the name `GITHUB_TOKEN`.
5. Put the address of the application in `ServiceUri` in `App/Services/ErrorReporter.cs`. Released versions keep using
   that address, so it must not change.

Test with `node --test` in this folder (Node.js 24 or later, no packages needed).
