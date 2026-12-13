# Alert Hub console

Angular 22 standalone console for Alert Hub.

## Development

```bash
corepack pnpm install
corepack pnpm start
```

The dev server runs on `http://localhost:4200` and proxies `/api` to
`http://localhost:8080` (see `proxy.conf.json`). Start the API and worker from
the repository root first.

There is no Zitadel login yet. The toolbar actor is written to
`localStorage` and sent as `X-AlertHub-Actor`; the API records it in the audit
trail. Do not treat this as authentication.

## Build

```bash
corepack pnpm run build
```

The production files land in `dist/alert-hub/browser`. The Dockerfile builds
them and serves them with nginx, proxying `/api` to the Compose `api` service.

## Generated API client

`src/app/core/api/generated` is generated from the API's Swagger document and
committed. Regenerate it with:

```bash
../../scripts/generate-api-client.sh
```

The generated code is excluded from Prettier and should not be edited by hand.

## Tests and formatting

```bash
corepack pnpm exec ng test --watch=false
corepack pnpm run format:check
```
