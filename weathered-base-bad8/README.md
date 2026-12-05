# Cloudflare Workers OpenAPI 3.1

This is a Cloudflare Worker with OpenAPI 3.1 using [chanfana](https://github.com/cloudflare/chanfana) and [Hono](https://github.com/honojs/hono).

This is an example project made to be used as a quick start into building OpenAPI compliant Workers that generates the
`openapi.json` schema automatically from code and validates the incoming request to the defined parameters or request body.

## Get started

1. Sign up for [Cloudflare Workers](https://workers.dev). The free tier is more than enough for most use cases.
2. Clone this project and install dependencies with `npm install`
3. Run `wrangler login` to login to your Cloudflare account in wrangler
4. Run `wrangler deploy` to publish the API to Cloudflare Workers

## Project structure

1. Your main router is defined in `src/index.ts`.
2. Each endpoint has its own file in `src/endpoints/`.
3. For more information read the [chanfana documentation](https://chanfana.pages.dev/) and [Hono documentation](https://hono.dev/docs).

## Development

1. Run `wrangler dev` to start a local instance of the API.
2. Open `http://localhost:8787/` in your browser to see the Swagger interface where you can try the endpoints.
3. Changes made in the `src/` folder will automatically trigger the server to reload, you only need to refresh the Swagger interface.

## Tests

Run `npm test` (vitest) and `npm run typecheck`. The Cloudflare build (`.cloudflare/build.sh`) runs both and will not publish if either fails.

## Due-dose reminders (Web Push)

Reminders are sent as payload-less Web Push messages signed with VAPID. The only secret is
`VAPID_PRIVATE_KEY`: an EC P-256 **private** JWK as JSON (`kty`, `crv`, `d`, `x`, `y`). The public key the
browsers subscribe with is derived from it and served at `GET /api/push/vapid-public-key`.

Generate a key pair (Node 20+):

```sh
node -e "crypto.subtle.generateKey({name:'ECDSA',namedCurve:'P-256'},true,['sign']).then(p=>crypto.subtle.exportKey('jwk',p.privateKey)).then(({kty,crv,d,x,y})=>console.log(JSON.stringify({kty,crv,d,x,y})))"
```

- **Production:** run `npx wrangler secret put VAPID_PRIVATE_KEY` and paste the JSON. Set it before the first
  deploy that contains reminders; without it the key endpoint returns 503 and no pushes are sent.
- **Local development:** put `VAPID_PRIVATE_KEY='<json>'` in `.dev.vars` (git-ignored).

Keep the key safe. Losing or rotating it invalidates every browser subscription; clients subscribe again the
next time they start.
