# Online Tools

A collection of tools that works directly in your browser.
Accessible at: <https://tools.meziantou.net>

## Hosting

The site is hosted on [Cloudflare Workers Static Assets](https://developers.cloudflare.com/workers/static-assets/).

[Open the Worker in the Cloudflare dashboard](https://dash.cloudflare.com/67153cc74361d5bdf8f64339c6ba9aaa/workers/services/view/meziantou-onlinetools/production)

- `wrangler.jsonc`: Cloudflare configuration
- `Meziantou.OnlineTools/wwwroot/_headers`: HTTP response headers

To test the published site locally:

```bash
dotnet publish Meziantou.OnlineTools --configuration Release --output artifacts/publish
npm ci
npm run wrangler -- dev
```

Every push to `main` is deployed by the [Publish application workflow](.github/workflows/ci.yml). It requires the `CLOUDFLARE_API_TOKEN` repository secret, a Cloudflare API token created from the "Edit Cloudflare Workers" template.
