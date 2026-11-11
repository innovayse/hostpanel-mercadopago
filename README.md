# Hostpanel Mercado Pago plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an
invoice on Mercado Pago's hosted checkout (Checkout Pro); the plugin reports the payment to the host and refunds it on request. It
is an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `mercadopago`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.5.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Mercado Pago API | Notes |
|---|---|---|
| Start a payment | `POST /checkout/preferences` | One item of quantity one in the configured currency, `unit_price` as an exact decimal, the order number as `external_reference`, and the host's return address as the success, pending and failure address with `auto_return` set to `approved`. The return address must be `https`. The payer is sent to `init_point`, which must be an `https` address on a Mercado Pago domain with no credentials in it, or the payment is refused. The order number is also the gateway order id the host stores. |
| Read the status | `GET /v1/payments/search` | Searches the payments of the order by `external_reference`, newest first, one page of 50. See "Settlement". |
| Refund | `GET /v1/payments/search`, then `POST /v1/payments/{id}/refunds` | A refund of the exact amount with an `X-Idempotency-Key`. See "Refunds". |

Amounts: the host works in integer minor units and Mercado Pago in decimal numbers of the main unit. The conversion moves the decimal
point by the currency's exponent and never rounds. An amount from Mercado Pago that is not exactly a whole number of minor units,
is negative, or does not fit a 64 bit integer reads as unknown, and an unknown amount is never paid.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which access token the plugin uses. An empty value means test; any other value is refused, so a typo cannot reach real money. |
| `test_access_token` | secret | no | The access token of a Mercado Pago test user. Used while the mode is `test`. Stored encrypted by the host and never logged. |
| `live_access_token` | secret | no | The production access token of the application. Used while the mode is `live`. Stored encrypted by the host and never logged. |
| `currency` | select (7 currencies) | yes | The one currency the plugin charges in: ARS, BRL, CLP, COP, MXN, PEN or UYU. It must be the currency of the country of your Mercado Pago account. The host offers Mercado Pago only for invoices in this currency. |

## Test and production credentials

Mercado Pago has one API address for both. The access token alone decides whether real money moves, so the plugin keeps the two apart
before any call is made:

- The token of the mode must be saved: `test_access_token` for `test`, `live_access_token` for `live`.
- In `live` mode the token must start with `APP_USR-`, so test credentials (which start with `TEST-`) are never sent as production
  ones. In `test` mode the token may start with `TEST-` or with `APP_USR-`, because the access token of a test user looks like a
  production token.
- A token must hold only the characters a bearer token may hold.
- The same token saved in both settings is refused in both modes, because nothing could then tell test from live.
- Every payment read back is checked against the mode: Mercado Pago marks a payment with `live_mode`, and a payment whose mode
  differs from the configured one, or that does not say, is never reported as paid and is never refunded.

A refused setting raises an error that names the setting and never the token.

## Settlement

Payments settle only through the host's status polling: the host calls `GetStatusAsync`, which reads Mercado Pago's own state every
time. The plugin takes no webhook, so the manifest declares no route, no capability and no external origin.

An order is `Paid` only when **exactly one** payment of the search took money (`approved`, or `refunded` in full, which is then
pending) and that payment checks out: its `external_reference` equals the order the host asked about, its `live_mode` matches the
mode, its currency is one the plugin knows, and its `transaction_amount` is a positive number that is exactly a whole number of minor
units. The status then carries the payment id, the amount and the currency for the host to compare with the invoice.

- A payment that took money but does not check out, or two payments that took money, keep the order pending and write a warning.
- A payment refunded in full is pending: it no longer holds the money.
- Every other status, a rejected or cancelled one included, is pending. Mercado Pago lets the payer try again on the same checkout
  page, so a failed attempt does not end the order, and the plugin never reports a payment as declined.
- An order nobody has paid yet is pending.
- An outage, a rate limit, a refused token, a 404, an answer that is not the expected JSON and a search with more payments than one
  page are all raised, so the host asks again. None is read as a declined payment.

## Refunds

The host calls `RefundAsync(RefundInstruction)`:

1. A blank `RefundId` is refused before any call, because the id is what makes a retry safe.
2. The plugin searches the order's payments and requires the same proof of payment as a status read.
3. The refunded total of the payment (`transaction_amount_refunded`) must be readable exactly, or the plugin throws and sends nothing.
4. When that total is at least `AlreadyRefundedMinor` plus the amount, the refund already happened: nothing is sent and the payment id
   is answered.
5. Otherwise the plugin posts the refund with an `X-Idempotency-Key` made from the payment id, the `RefundId` and the amount, so a
   retry returns the first refund. The refund must come back `approved` or `in_process`; a rejected, cancelled or unknown status is
   raised and never reported as done.

The overload without a refund id cannot tell a retry from a new refund: it sends under a fresh key every time and does not read the
refunded total. The host calls the overload with the refund id.

The plugin does not implement `IPaymentCancelPlugin`: a preference nobody pays needs no call.

## Set up in Mercado Pago

1. Create an application in the Mercado Pago developer panel and use Checkout Pro.
2. For testing, create a test seller account and a test buyer account under Your integrations, Test accounts, and copy the access
   token of the test seller into `test_access_token`.
3. For production, copy the production access token of the application into `live_access_token`.
4. Pick the `currency` of your account's country.

## Install

1. Download the signed ZIP from the plugin page on the plugin marketplace and check it against the `.sha256` file.
2. Add the public key of the release to the host: `PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey` (the key id and public key are published with the download). A package
   signed with an unknown key is refused with `PLUGIN_SIGNATURE_KEY_UNKNOWN`.
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the Mercado Pago card, enter the access tokens, choose test first, save and enable.

## Testing with a test user

Set `mode` to `test`, create an invoice in the configured currency, pay it as the test buyer with a Mercado Pago test card, return to
the panel, and check that the invoice is paid and the Gateway Transaction Log shows the payment id. Then refund from the admin
invoice and check the refund in the Mercado Pago panel.

## Development

```bash
dotnet restore Innovayse.Hostpanel.Plugins.MercadoPago.sln
dotnet build Innovayse.Hostpanel.Plugins.MercadoPago.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.MercadoPago.sln -c Release
```

The tests run against a fake HTTP handler that answers canned Mercado Pago JSON, so they need no network and no credentials. They
cover the request bodies and headers, the checkout address check, the status mapping with every distrusted answer, refunds and their
retry, configuration, the credential separation, the layer rules, and that `plugin.json` reads as the SDK manifest, names the entry
point and declares exactly the settings the code reads.

Layout:

```
src/Innovayse.Hostpanel.Plugins.MercadoPago/
  Domain/            currencies, amounts, access tokens, checkout hosts, idempotency keys, the proof of payment, enums
  Application/       MercadoPagoPaymentGateway (the entry point), status mapping, Interfaces/IMercadoPagoApi (the port)
  Infrastructure/    MercadoPagoApiClient, request bodies, endpoints, Dtos/ (Mercado Pago JSON), Configuration/, Exceptions/
  plugin.json        the manifest shipped in the package
  assets/icon.svg    the plugin icon named by "icon" in plugin.json (plain SVG, no script or external reference)
screenshots/   the cover and three screenshots the marketplace shows (WebP, 1600 by 1000, at most 2 MiB each), shipped in the package
design/        the editable SVG source of each image (not packaged)
tests/Innovayse.Hostpanel.Plugins.MercadoPago.Tests/   mirrors src/, plus Architecture/ and Support/
rules/                                                 the house rules for this repository (start with rules/README.md)
.github/workflows/                                     ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`. In short: XML documentation on every type and member including private ones and tests,
braces on every block, one type per file, closed value sets are enums, and a secret is never logged or put in an exception
message.

## Signing and release

The package is signed with an Ed25519 key that belongs to Innovayse. The private key exists only as a secret of the
protected `release` environment of this repository; it is never in the repository, in a log or on a branch workflow.
The steps, the one-time setup and the marketplace upload are the same as for the other Innovayse payment plugins and are
described in `rules/plugin.md` and in the header of `.github/workflows/release.yml`.

1. Raise `<Version>` in the project file and `version` in `plugin.json` to the same number, and add a `CHANGELOG.md` section
   headed `## [X.Y.Z]` with at least 10 characters of notes.
2. Merge to `main` once `ci.yml` is green.
3. Push the tag `vX.Y.Z` on the merged commit. `release.yml` checks the versions, builds and tests, waits for a reviewer to
   approve the `release` environment, signs `Innovayse.Hostpanel.Plugins.MercadoPago.dll`, `plugin.json`, `CHANGELOG.md`,
   `assets/icon.svg` and the `screenshots/` images, publishes `hostpanel-mercadopago-X.Y.Z.zip` with its SHA-256 as a GitHub
   release and uploads the same zip to the plugin marketplace. The plugin id `mercadopago` must already exist under the official
   publisher.

## Assumptions to verify in the sandbox

The behaviour below follows Mercado Pago's published documentation as far as it could be read and has been tested only against canned
answers. Confirm it with a test user before going live:

- `POST /checkout/preferences` accepts an item with `currency_id` and a decimal `unit_price`, an `external_reference`, `back_urls` and
  `auto_return: approved`, and answers `id` and `init_point`. The plugin sends the payer to `init_point` in test mode too and never to
  `sandbox_init_point`.
- `GET /v1/payments/search` filters by `external_reference`, honours `sort=date_created`, `criteria=desc` and `limit=50`, and answers
  `results` and `paging.total`.
- Each payment carries `id` (a whole number), `status`, `external_reference`, `currency_id`, `transaction_amount` (the price of the
  order, without financing costs), `transaction_amount_refunded` (also when it is zero) and `live_mode` (`false` for a test user,
  `true` for production). If `live_mode` is missing, test payments stay pending with a warning, and so do live ones.
- The access token of a test user starts with `APP_USR-`, like a production token, and test credentials may start with `TEST-`.
- `POST /v1/payments/{id}/refunds` takes a decimal `amount` and an `X-Idempotency-Key`, and answers the refund `id` and a `status` of
  `approved` or `in_process`. How long Mercado Pago remembers a key is not assumed: the refunded total is read first for that reason.
- A payer whose payment was rejected or cancelled can pay again on the same checkout page, which is why such a status stays pending.
- An error body carries a short `error` code, and an answer carries an `X-Request-Id` header. Only those two are ever shown.
- The currencies in the `currency` setting use their ISO minor units here (two decimals, none for CLP), and a Mercado Pago account
  accepts them. Colombian pesos are written with two decimals.
- The item title limit of 250 characters is a safe guess, not a documented limit.

## Brand assets

The Mercado Pago name and logo belong to Mercado Pago. The logo in `src/Innovayse.Hostpanel.Plugins.MercadoPago/assets/icon.svg`
and in the images under `design/` and `screenshots/` is Mercado Pago's own logo as published on its official logo page, with its
shapes and colours unchanged (the icon only gains a `role` and a `title`), used only to identify the integration. Source: the
download of that page, `https://http2.mlstatic.com/storage/pog-cm-admin/calm-assets/Logos%20Mercado%20Pago%202025--fb6f16c9.zip`,
linked from `https://www.mercadopago.com.ar/mp/logo-oficial`. The icon is `Uso digital - RGB/SVGs/MP_RGB_HANDSHAKE_color_vertical.svg`
and the images use `Uso digital - RGB/SVGs/MP_RGB_HANDSHAKE_color_horizontal.svg`. This plugin is made and published by Innovayse.

## Security

- The access tokens are `Secret` settings, kept out of logs, exception messages, URLs and `ToString`.
- Responses from Mercado Pago are never copied into errors: a failure carries the operation, the HTTP status, Mercado Pago's error code
  and its request id only.
- Mercado Pago ids are escaped before they are put in a path or a query.
- The token must positively suit the mode before any call is made.
- The payer is only sent to an `https` address on a Mercado Pago domain.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.
