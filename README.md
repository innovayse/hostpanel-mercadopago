# Hostpanel Mercado Pago plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse.
Clients pay an invoice on Mercado Pago's hosted checkout (Checkout Pro); the plugin reports the payment to the host and
refunds it on request. It is an external plugin: a separate .NET class library that references only the published
`Hostpanel.Sdk` package.

- Plugin id: `mercadopago`, type `Payment`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Mercado Pago API | Notes |
|---|---|---|
| Start a payment | `GET /users/me` (only for a production-looking token, in either mode), then `POST /checkout/preferences` | The invoice lines of the host as items when they add up exactly to the invoice total (whole quantities, positive prices, at most 20 lines), otherwise one item of quantity one for the whole invoice, in the configured currency, `unit_price` as an exact decimal, the order number as `external_reference`, and the host's return address as the success, pending and failure address with `auto_return` set to `approved`. The preference expires after the checkout lifetime, seven days unless `checkout_lifetime_hours` says otherwise (`expires`, `expiration_date_from`, `expiration_date_to`). The settings for excluded payment types and methods, installments, the statement descriptor and binary mode are written only when they are set. The return address must be `https`. The payer is sent to `init_point`, which must be an `https` address on a Mercado Pago domain with no credentials in it, or the payment is refused. The order number is also the gateway order id the host stores. |
| Read the status | `GET /v1/payments/search`, and `GET /checkout/preferences/search` only when no payment can still end in money | Searches the payments of the order by `external_reference`, newest first, one page of 50. See "Settlement". |
| Cancel | `GET /v1/payments/search`, `GET /checkout/preferences/search`, then `PUT /checkout/preferences/{id}` for each open page | Ends the open checkout pages of an unpaid order. See "Cancelling an unpaid order". |
| Refund | `GET /v1/payments/{id}` (or `GET /v1/payments/search` without a transaction id), then `POST /v1/payments/{id}/refunds`, or `GET /v1/payments/{id}/refunds` for a retry | A refund of the exact amount with an `X-Idempotency-Key`. See "Refunds". |

Amounts: the host works in integer minor units and Mercado Pago in decimal numbers of the main unit. The conversion
moves the decimal point by the currency's exponent and never rounds. An amount from Mercado Pago that is not exactly a
whole number of minor units, is negative, or does not fit a 64 bit integer reads as unknown, and an unknown amount is
never paid.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which access token the plugin uses. An empty value means test; any other value is refused, so a typo cannot reach real money. |
| `test_access_token` | secret | no | The access token of a Mercado Pago test user. Used while the mode is `test`. Stored encrypted by the host and never logged. |
| `live_access_token` | secret | no | The production access token of the application. Used while the mode is `live`. Stored encrypted by the host and never logged. |
| `currency` | select (7 currencies) | yes | The one currency the plugin charges in: ARS, BRL, CLP, COP, MXN, PEN or UYU. It must be the currency of the country of your Mercado Pago account. The host offers Mercado Pago only for invoices in this currency. |
| `checkout_lifetime_hours` | number, 1 to 720 | no | How many hours a checkout page stays payable after it is made. Empty means 168, seven days. Pix and boleto pay late, so keep it long enough for them. |
| `expiry_grace_minutes` | number, 0 to 1440 | no | How many minutes after a page expires the plugin still waits before it declines an unpaid order. Empty means 60. A payer who opened the page just before it expired may still finish, and the two clocks may differ a little. |
| `excluded_payment_types` | text | no | Comma separated ids of the payment types the checkout page leaves out, for example `ticket,atm` (`payment_methods.excluded_payment_types`). Each id is lower case letters, digits or underscores, at most 40 characters, at most 30 ids, none repeated. The plugin keeps no list of ids, because they differ by country and change; Mercado Pago refuses one it does not know. |
| `excluded_payment_methods` | text | no | The same for payment methods, for example `visa` (`payment_methods.excluded_payment_methods`). |
| `max_installments` | number, 1 to 36 | no | The most installments the payer may choose (`payment_methods.installments`). Empty leaves it to Mercado Pago. |
| `default_installments` | number, 1 to 36 | no | The installments the page preselects (`payment_methods.default_installments`), not more than `max_installments`. Empty leaves it to Mercado Pago. |
| `statement_descriptor` | text | no | The text on the payer's card statement (`statement_descriptor`), at most 16 characters. Empty keeps the one saved in the Mercado Pago account. |
| `binary_mode` | boolean | no | `true` makes a payment only approved or rejected at once (`binary_mode`), never pending. **It conflicts with Pix and boleto**, which stay pending until the payer pays, so a payment by them would be rejected; leave it off, or exclude those types, when you offer them. Empty means off. |
| `expire_at_due_date` | boolean | no | `true` ends the checkout page of an invoice with a due date at that date instead of after the checkout lifetime, and never later than 720 hours from now. Pix and boleto paid after the due date are then refused by the checkout. Empty means off. |
| `webhook_secret` | secret | no | The secret of your Mercado Pago application that signs its notifications (Your integrations, Webhooks, Configure notification). With it saved the plugin asks for notifications and checks their signature; empty asks for none and refuses every notification. Stored encrypted by the host and never logged. |

A checkout setting that is not allowed (a number outside its limits, an id that is not a plain id, a descriptor over 16
characters, a `binary_mode` that is not `true` or `false`, default installments above the most) is refused before any
call with an error that names the setting. A status read needs only `expiry_grace_minutes`, so a bad setting that only a
new payment uses does not stop it.

**Inputs the plugin does not read.** `PaymentInstruction.Language` is not used because Checkout Pro picks the language
of the page from the payer. `PaymentInstruction.CustomerRef` is not used because it belongs to saved payment methods,
which this plugin does not offer. What the host knows of the payer is sent to prefill the checkout page: the email, the name as
one text and, for a Brazilian payer, the CPF (eleven digits). The phone is not sent, because Mercado Pago takes an area
code and a number apart and the host gives one text. No other tax id is sent, because its type depends on the country
and has not been confirmed (see "Not implemented"). None of it is ever logged.

## Test and production credentials

Mercado Pago has one API address for both. The access token alone decides whether real money moves, and for Checkout
Pro the prefix of a token cannot tell the two apart: Mercado Pago creates a test seller account together with the
application, and its credentials are the test credentials, so the **test access token starts with `APP_USR-`, like a
production token** (see "Test accounts" in the Checkout Pro documentation, and the credential prefix reference in the
developer documentation index). The plugin therefore keeps the two apart before any call is made:

- The token of the mode must be saved: `test_access_token` for `test`, `live_access_token` for `live`.
- In `live` mode the token must start with `APP_USR-`, so credentials that start with `TEST-` are never sent as
  production ones.
- A token that starts with `APP_USR-` is checked against the account it belongs to before the first preference of a
  payment is made: the plugin reads the account of the token (`GET /users/me`) and looks for the `test_user` tag.
  In `test` mode the tag is required, so a production token pasted into the test setting is stopped before it can take
  real money. In `live` mode the tag is refused, so the access token of a test seller pasted into the live setting
  starts no payment that would move no money. An answer without tags reads as an account without the tag, and a
  failed read starts no payment and sends no preference.
- In `test` mode a token that starts with `TEST-` is accepted as it is.
- A token must hold only the characters a bearer token may hold.
- The same token saved in both settings is refused in both modes, because nothing could then tell test from live.
- Every payment read back is checked against the mode: Mercado Pago marks a payment with `live_mode`, and a payment
  whose mode differs from the configured one, or that does not say, is never reported as paid and is never refunded.

What this does not cover, stated plainly: the account read happens when a payment is started, not on a status read or a
refund, and `live_mode` is only a check after the fact (it protects the invoice, not the payer). The `test_user` tag is
an assumption that has to be verified with a test user (see "Assumptions to verify in the sandbox"); if Mercado Pago
names test users differently, test mode with an `APP_USR-` token fails closed with an error that names the setting and
nothing is charged, while live mode would not recognise a test seller token and rely on the `live_mode` check alone.

A refused setting raises an error that names the setting and never the token.

**Why there are two tokens and a mode.** The mode is the merchant's stated intent and the explicit guard that does not
depend on anything Mercado Pago answers. The account read could, in principle, tell a test seller from a production
account and make the mode and one of the tokens unnecessary, but it rests on the `test_user` tag, which is unverified
(see "Assumptions to verify in the sandbox"), and one token setting would also make switching between test and live a
matter of pasting credentials in and out. So the three settings stay until the tag has been confirmed with a test
account. Removing a setting also needs a major version, because a stored value is keyed by its name.

## Settlement

Payments settle only through the host's status polling: the host calls `GetStatusAsync`, which reads Mercado Pago's own
state every time. The signed payment webhook (see "Webhook") only asks the host to read an order sooner; it never marks anything paid.

An order is `Paid` only when **exactly one** payment of the search is `approved` and that payment checks out: its
`external_reference` equals the order the host asked about, its `live_mode` matches the mode, its currency is exactly
one the plugin knows (the vendor's `currency_id` is matched as written, not in any case), and its `transaction_amount`
is a positive number that is exactly a whole number of minor units. The status then carries the payment id, the amount
and the currency for the host to compare with the invoice. A refunded payment beside an approved one is history: the
approved one pays the order, but a refund then has no single payment to aim at and is refused.

Status words are matched exactly as Mercado Pago documents them (`approved`, `in_process`, `charged_back` and so on):
another case, another spelling, a space around the word or a list is an unknown status, which is never money and never
a finished attempt. The status word handed to the host as its raw status is kept only when it is a short identifier
(1 to 64 ASCII letters, digits, underscores or hyphens); anything else is dropped whole.

- A payment that is approved but does not check out, or two approved payments, keep the order pending and write a
  warning.
- A payment of the order that Mercado Pago reports as `charged_back` (the issuer took the money back), and no payment that
  took money, is `Reversed`, whatever the checkout page's expiry: the host reopens the invoice only after this read, once
  per payment. The payment must check out like a paid one (the order's own, of the mode, a known currency, an exact
  amount), so a charge-back of another order reverses nothing. A new approved payment of the same order makes it `Paid`
  again.
- When the newest payment of the order was `rejected`, its `status_detail` is mapped to the host's fixed list of failure
  reasons (`FailureReason`) so the payer is told why in their own language: `cc_rejected_insufficient_amount` to
  insufficient funds, the `cc_rejected_bad_filled_*` details to invalid payment details, `cc_rejected_3ds_mandatory` to
  authentication failed, `cc_rejected_card_disabled` to payment method blocked, `cc_rejected_invalid_installments` to
  payment method not supported, `cc_rejected_high_risk` and `cc_rejected_blacklist` to fraud suspected,
  `cc_rejected_max_attempts` to limit exceeded, `cc_rejected_card_error` to processing error, every other
  `cc_rejected_*` to declined. No detail, or one that is not a card refusal, gives no reason. The order stays pending
  while the page can still be paid; the reason is kept when it is declined after the page expired. No Mercado Pago text
  reaches the payer, and the detail is never logged.
- A payment refunded in full is `Declined`, as the host's contract says of a refunded payment. It no longer holds the
  money. When several payments of the order were all refunded in full, none of them is the one to answer for, so the
  order stays pending until every checkout page has expired (see below) and is then `Declined`.
- A payment that may still end in money (`pending`, `in_process`, `in_mediation`, `authorized`, or a status the plugin
  does not know) keeps the order pending.
- A failed attempt (`rejected`, `cancelled`, `charged_back`) keeps the order pending while the checkout page can still
  be paid, so the payer can try again on the same page. The checkout page expires after the checkout lifetime
  (`checkout_lifetime_hours`, seven days by default) and a grace period is added after the expiry
  (`expiry_grace_minutes`, one hour by default), because a payer who opened the page just before it expired may still
  finish the payment and the two clocks may differ a little. When no payment took
  money, none can still end in money, and every checkout page of the order (`GET /checkout/preferences/search`) has
  expired past the grace period, the order is `Declined` and one information line is written. A page that does not say
  it expires, or no page on record, proves nothing and the order stays pending.
- An order nobody has paid yet is pending until its pages expire.
- An outage, a rate limit, a refused token, a 404, an answer that is not the expected JSON, a list with an empty
  entry, an answer longer than the plugin reads, and a search that holds more results than one page or does not say how
  many it holds are all raised, so the host asks again. None is read as a declined payment. The failure kind says
  whether asking again can help: `RateLimited`, `Unavailable` and `Transport` are transient, `Unauthorized` and
  `Rejected` are not.

The completeness of a search is checked where Mercado Pago states it. The payment search states its total in the
`paging` block. The preference search states it at the top level of the answer, next to `elements` and the offset of
the next page, and has no `paging` block: that is the shape of the page type of Mercado Pago's official Java SDK
(`PreferenceClient.search`, `MPElementsResourcesPage`). Each search is read with its own wire record and its own total,
and a page whose total is missing or larger than the entries it holds is raised. The preference search shape comes from
that SDK and not from a published schema, so it has to be checked in the sandbox (see "Assumptions to verify in the
sandbox").

## Webhook

The manifest declares the `endpoints` capability and one callback route, `POST /webhook`. When the host gives its
callback address (`PaymentInstruction.CallbackBaseUrl`) and `webhook_secret` is saved, a new preference asks Mercado Pago
to notify that address (`notification_url`). Without either, no notification is asked for and payments work as before
through the host's status polling. A missing callback address never refuses a payment.

A notification is handled in this order:

1. The signature is checked first, in constant time, against the secret. A notification without a valid one, or any
   notification while no secret is saved, is answered `403` and nothing else is read or done.
2. A valid notification of another type than `payment`, or without a payment id, is answered `200` and ignored.
3. For a payment the plugin reads it (`GET /v1/payments/{data.id}`), takes its `external_reference`, which is the order
   number, and asks the host to read that order again (`RequestOrderReadAsync`). A host without that capability is just
   answered `200`. A payment Mercado Pago cannot give makes the call fail, so Mercado Pago sends the notification again.

The notification never marks anything paid: the host answers by calling the status read, which asks Mercado Pago itself.
No setting turns the signature check off.

## Cancelling an unpaid order

The plugin implements `IPaymentCancelPlugin`. Mercado Pago has no call that cancels a preference; the only way to close
one early is to move its expiry (`PUT /checkout/preferences/{id}` with `expires` and `expiration_date_to`). The gateway
order id is the order number, not the preference id, so the plugin finds the pages through the preference search by
`external_reference`, the same search a status read uses, and needs no id of its own to be carried:

1. It searches the payments of the order. A payment that took money, or one that may still end in money (`pending`,
   `in_process`, `authorized`, `in_mediation` or an unknown status), makes the order `NotCancellable`, and nothing is
   touched.
2. It searches the checkout pages of the order. None on record is `NotCancellable`, because nothing proves the payer cannot
   pay.
3. A page whose expiry has already passed (no grace here) is gone. When every page is gone the outcome is
   `AlreadyCancelled`.
4. Otherwise each open page is ended by moving its expiry to the moment of the call, and the outcome is `Cancelled`. A
   refusal, or a page the search lists without an id, is raised, never reported as cancelled.

A cancelled order is read as `Declined` by the status read once the grace period after the new expiry has passed
(`expiry_grace_minutes`). Every attempt of a payer still makes its own preference, so an abandoned attempt stays payable
until it expires or the host cancels it; set `checkout_lifetime_hours` to the longest you want an unpaid page to live.

## Refunds

The host (0.12.0 and later) calls `StartRefundAsync(RefundInstruction)`, and `GetRefundStateAsync` until the refund is
settled; `RefundAsync(RefundInstruction)` starts the same refund and answers its reference. A refund Mercado Pago approved
is `Completed`; one that is `in_process` is `Pending`, the host keeps its amount reserved and asks again; a listed refund
that ends `rejected` or `cancelled` is `Failed`. `GetRefundStateAsync` finds the refund by its reference among the refunds
of the payment (`GET /v1/payments/{id}/refunds`) and throws when it is not listed or its status is not known. The steps
of starting a refund are:

1. A `RefundId` that is empty, longer than 64 characters or holds anything but visible ASCII (a space, a line break, a
   control character, a non ASCII letter) is refused before any call, because the id is what makes a retry safe.
2. When the host hands back the transaction id it recorded as paid, the plugin reads that one payment
   (`GET /v1/payments/{id}`), which leaves no doubt about which payment is meant. Without an id (a payment recorded before
   the host kept it) it searches the order's payments and requires exactly one payment that took money. Either way the
   payment needs the same proof as a status read: it is the order's own, of the configured mode, in a known currency, with
   an amount that reads exactly.
3. The refunded total of the payment (`transaction_amount_refunded`) must be readable exactly, or the plugin throws and
   sends nothing.
4. When that total is at least `AlreadyRefundedMinor` plus the amount, the refund already happened and nothing is sent.
   The plugin reads the refunds of the payment (`GET /v1/payments/{id}/refunds`) and answers the id of the one accepted
   refund (`approved` or `in_process`) whose amount is exactly the asked amount. If there is none, or more than one,
   the id would be a guess: the plugin throws a `RefundUnidentified` failure and sends nothing. The payment id is never
   answered in place of a refund id.
5. Otherwise the plugin posts the refund with an `X-Idempotency-Key` made from the payment id, the `RefundId` and the
   amount, so a retry returns the first refund. The refund must come back `approved` or `in_process`; a rejected,
   cancelled or unknown status is raised and never reported as done.


## Set up in Mercado Pago

1. Create an application in the Mercado Pago developer panel and use Checkout Pro.
2. For testing, create a test seller account and a test buyer account under Your integrations, Test accounts, and copy
   the access token of the test seller into `test_access_token`.
3. For production, copy the production access token of the application into `live_access_token`.
4. Pick the `currency` of your account's country.
5. Optionally set the checkout lifetime, the payment types and methods to leave out, the installments, the statement descriptor and binary mode (see "Settings").

## Install

1. Download the signed ZIP from the plugin page on the plugin marketplace and check it against the `.sha256` file.
2. Add the public key of the release to the host: `PluginSigning__OperatorKeys__0__KeyId` and
   `PluginSigning__OperatorKeys__0__PublicKey` (the key id and public key are published with the download). A package
   signed with an unknown key is refused with `PLUGIN_SIGNATURE_KEY_UNKNOWN`.
3. In Hostpanel open Settings, Plugin Manager, Install Plugin and upload the ZIP. Restart from the banner.
4. Open Integrations, the Mercado Pago card, enter the access tokens, choose test first, save and enable.

## Testing with a test user

Set `mode` to `test`, create an invoice in the configured currency, pay it as the test buyer with a Mercado Pago test
card, return to the panel, and check that the invoice is paid and the Gateway Transaction Log shows the payment id. Then
refund from the admin invoice and check the refund in the Mercado Pago panel.

## Development

```bash
dotnet restore Innovayse.Hostpanel.Plugins.MercadoPago.sln
dotnet build Innovayse.Hostpanel.Plugins.MercadoPago.sln -c Release
dotnet test Innovayse.Hostpanel.Plugins.MercadoPago.sln -c Release
```

The tests run against a fake HTTP handler that answers canned Mercado Pago JSON, and a fake clock for the timeout and
the expiry of a checkout page, so they need no network and no credentials. They cover the request bodies and headers,
the checkout address check, the exact status words and property names, the status mapping with every distrusted answer
and the expiry of the checkout page, the timeout, the size limit and the final host of an answer, refunds and their
retry, configuration, the credential separation including the account proof in both modes, what a failure reveals, the
layer rules, and that `plugin.json` reads as the SDK manifest, names the entry point and declares exactly the settings
the code reads.

Layout:

```
src/Innovayse.Hostpanel.Plugins.MercadoPago/
  Domain/            currencies, amounts, access tokens, modes, checkout settings and the checks of their ids,
                     checkout hosts, idempotency keys, status words, the proof of payment, the items and the payer of a
                     preference, the webhook signature, enums
  Application/       MercadoPagoPaymentGateway (the entry point), status mapping, the webhook handler,
                     Interfaces/IMercadoPagoApi (the port)
  Infrastructure/    MercadoPagoApiClient, request bodies, endpoints, MercadoPagoMapper (the one place wire
                     records become Domain types), Dtos/ (Mercado Pago JSON, read and written), Configuration/
                     (the setting keys and MercadoPagoSettingsReader, the one place settings are read and checked),
                     Exceptions/
  plugin.json        the manifest shipped in the package
  assets/icon.svg    the plugin icon named by "icon" in plugin.json (plain SVG, no script or external reference)
screenshots/   the cover and three screenshots the marketplace shows (WebP, 1600 by 1000, at most 2 MiB each),
               shipped in the package
design/        the editable SVG source of each image (not packaged)
tests/Innovayse.Hostpanel.Plugins.MercadoPago.Tests/   mirrors src/, plus Architecture/ and Support/
rules/                                                 the house rules for this repository (start with rules/README.md)
.github/workflows/                                     ci.yml, release.yml
```

See `CONTRIBUTING.md` and `rules/`. In short: XML documentation on every type and member including private ones and
tests, braces on every block, one type per file, closed value sets are enums, and a secret is never logged or put in an
exception message.

## Signing and release

The package is signed with an Ed25519 key that belongs to Innovayse. The private key exists only as a secret of the
protected `release` environment of this repository; it is never in the repository, in a log or on a branch workflow.
The steps, the one-time setup and the marketplace upload are the same as for the other Innovayse payment plugins and are
described in `rules/plugin.md` and in the header of `.github/workflows/release.yml`.

1. Raise `<Version>` in the project file and `version` in `plugin.json` to the same number, and add a `CHANGELOG.md`
   section headed `## [X.Y.Z]` with at least 10 characters of notes.
2. Merge to `main` once `ci.yml` is green.
3. Push the tag `vX.Y.Z` on the merged commit. `release.yml` checks the versions, builds and tests, waits for a
   reviewer to approve the `release` environment, signs `Innovayse.Hostpanel.Plugins.MercadoPago.dll`, `plugin.json`,
   `CHANGELOG.md`, `assets/icon.svg` and the `screenshots/` images, publishes `hostpanel-mercadopago-X.Y.Z.zip` with
   its SHA-256 as a GitHub release and uploads the same zip to the plugin marketplace. The plugin id `mercadopago` must
   already exist under the official publisher.

## Assumptions to verify in the sandbox

The behaviour below follows Mercado Pago's published documentation as far as it could be read and has been tested only
against canned answers. Confirm it with a test user before going live:

- `POST /checkout/preferences` accepts an item with `currency_id` and a decimal `unit_price`, an `external_reference`,
  `back_urls` and `auto_return: approved`, and answers `id` and `init_point`. The plugin sends the payer to
  `init_point` in test mode too and never to `sandbox_init_point`.
- `GET /v1/payments/search` filters by `external_reference`, honours `sort=date_created`, `criteria=desc` and
  `limit=50`, and answers `results` and `paging.total`.
- Each payment carries `id` (a whole number), `status`, `external_reference`, `currency_id`, `transaction_amount` (the
  price of the order, without financing costs), `transaction_amount_refunded` (also when it is zero) and `live_mode`
  (`false` for a test user, `true` for production). If `live_mode` is missing, test payments stay pending with a
  warning, and so do live ones.
- **Unverified: whether a payment made with the credentials of a test seller really carries `live_mode: false`.** The
  plugin relies on it twice: a test payment is never reported as paid in `live` mode, and a live payment is never
  reported as paid in `test` mode. If test payments carry `live_mode: true`, they are read as paid in `live` mode, and
  the account check of a production-looking token (above) is then the only barrier. Pay once with a test buyer in each
  mode and read the field.
- The test credentials of a Checkout Pro application are the credentials of a test seller account and start with
  `APP_USR-`, like a production token, so the prefix cannot tell the two apart. The Checkout Pro documentation says so
  ("Test accounts": the test seller is created with the application and its credentials become the test credentials,
  "this is why your test Access Token starts with the prefix `APP_USR`"), and the credential prefix reference in the
  developer documentation index says `APP_USR-` is used for Checkout Pro test accounts and `TEST-` for other products.
  Mercado Pago's published OpenAPI specification has no account read, so how a test user is told apart through the API
  is **not documented there**.
- **Unverified, and the one thing to check first:** `GET /users/me` with the access token of a test seller answers a
  JSON object whose `tags` array holds `test_user`, and the same read with a production token does not. The plugin
  relies on exactly that (the tag is matched as written) before it starts a payment with an `APP_USR-` token. The
  sources to check it against are the documentation of the users resource of the Mercado Libre developer platform, which
  lists the tags of a user and names `test_user` among them, and the documentation of the test users that platform
  creates (`POST /users/test_user`); neither has been confirmed to describe a Checkout Pro test seller. If the tag
  differs, test mode refuses to start payments with an `APP_USR-` token, which is safe but unusable until the constant
  in `MercadoPagoMapper` is corrected.
- **To watch during the sandbox check: the kind of account is checked only when a payment starts.** The account read
  (`GET /users/me`) runs before the first preference of a payment and nowhere else. A status read and a refund send the
  saved token of the mode as it is, because they start no payment, and stay in their mode through the `live_mode` flag
  of each payment (above). So when the token of a mode is replaced by one of the other kind after payments exist, the
  plugin does not notice it by itself. With a test buyer, start a payment in each mode, then save a token of the other
  kind, read the status of that order and ask for a refund of it. Confirm that the order is not reported as paid by a
  payment of the other mode and that no refund is sent for it. If a swapped token can still read or refund, the account
  check would have to run on those two calls too, which is a change of the plugin and not of a setting.
- **Unverified: the host of the account read.** The plugin calls `GET https://api.mercadopago.com/users/me`, the only
  host it is allowed to call. The users resource is documented on the Mercado Libre platform, whose API host is
  `api.mercadolibre.com`. Confirm that `api.mercadopago.com/users/me` answers with the same user object, `tags`
  included. If only the other host answers, the plugin has to learn that host as a second allowed one (and the final
  host check of an answer with it), which is a change of the plugin and not of a setting.
- `POST /checkout/preferences` accepts `expires: true`, `expiration_date_from` and `expiration_date_to` written as
  `yyyy-MM-ddTHH:mm:ss.fff+00:00`, and an expired preference can no longer be paid.
- **Unverified: ending a page.** `PUT /checkout/preferences/{id}` with `expires: true` and `expiration_date_to` set to
  the present moment makes the page unpayable at once, and answers the updated preference. The update reference lists
  the expiry fields, but does not say how an expiry in the past or equal to now is treated. Check with a test account
  that the page of a cancelled order can no longer be paid. The search that finds the pages is the unverified one below.
- **Not confirmed against a published list:** `payment_methods.excluded_payment_types` and
  `excluded_payment_methods` (lists of objects with an `id`), `installments` (1 to 36 as documented),
  `default_installments`, `statement_descriptor` (16 characters) and `binary_mode`. The documentation read confirms the
  exclusion lists, `installments` and `binary_mode`; `default_installments` and the length of the descriptor are from the
  API reference as remembered and need a check with a test account, as does what the page shows for each.
- A Pix or boleto payment stays `pending` (or `in_process`) until the payer pays, and the plugin keeps the order pending
  while the page can still be paid. Check how long Mercado Pago holds a Pix or boleto payment open for your country, and
  set `checkout_lifetime_hours` at least that long. The plugin does not set a method specific expiry for Pix or boleto:
  the page expiry applies to the page, and how it relates to the expiry of an already created Pix or boleto payment is
  not documented here.
- **Unverified: the shape of the preference search.** `GET /checkout/preferences/search` filters by `external_reference`
  and `limit`, and answers a top level `total`, the offset of the next page (`next_offset`) and `elements`, each with
  `expires` and `expiration_date_to`, and no `paging` block. That is the page type of the official Java SDK
  (`PreferenceClient.search`, `MPElementsResourcesPage`); it is not in a published schema. The plugin reads `total` and
  `elements` only, and raises a page whose `total` is missing or larger than the elements it holds. Check in the
  sandbox that a search with one preference answers `total: 1` and one element, and that a search with none answers
  `total: 0`. If `total` were named differently, every status read that reaches the preferences would be raised as an
  incomplete list, which is safe but stops orders from ending.
- `GET /v1/payments/{id}/refunds` answers a JSON array of refunds, each with `id`, `amount` and `status`. Mercado Pago's
  OpenAPI specification describes the schema of one refund for that call, so the array form is what the plugin assumes
  and anything that is not an array is refused as an unexpected answer. A refund that is `approved` or `in_process` and
  has exactly the asked amount is the one a retry answers; two of them are ambiguous and throw.
- Status words are the lower case words of the documentation, with underscores. Any other spelling is read as unknown
  on purpose. Property names are matched with their case too: a name in another case reads as a missing member.
- `POST /v1/payments/{id}/refunds` takes a decimal `amount` and an `X-Idempotency-Key`, and answers the refund `id` and
  a `status` of `approved` or `in_process`. How long Mercado Pago remembers a key is not assumed: the refunded total is
  read first for that reason.
- A payer whose payment was rejected or cancelled can pay again on the same checkout page, which is why such a status
  stays pending.
- An error body carries a short `error` code, and an answer carries an `X-Request-Id` header. Only those two are ever
  shown, and only when each is 1 to 64 ASCII letters, digits, underscores or hyphens; anything else is dropped whole so
  a log line cannot be forged.
- No answer of the calls above is longer than 4 MiB, which is the most the plugin reads. A page of 50 payments is far
  smaller, but the size of a payment in the answer is not documented; an answer over the limit is raised as an
  unexpected answer.
- The currencies in the `currency` setting use their ISO minor units here (two decimals, none for CLP), and a Mercado
  Pago account accepts them. Colombian pesos are written with two decimals.
- The item title limit of 250 characters is a safe guess, not a documented limit.
- **Unverified: the preference `payer` object.** The reference example shows `payer.name`, `payer.email` and
  `payer.identification` with `type: "CPF"`. Whether a name sent without a surname, or a CPF with a wrong check digit, is
  accepted when the preference is created is not documented. If Mercado Pago refuses the preference for the payer, the
  fix is a change of the plugin, so create one payment with a Brazilian test payer first.
- **Unverified: several items.** The reference example shows `items` with `title`, `description`, `quantity`,
  `unit_price` and `currency_id`. The plugin sends only the title, a whole quantity and the unit price, at most 20
  items, and falls back to one item above that because no maximum is documented.
- **Unverified: signed notifications from a preference.** The signature scheme is documented for the notifications
  configured in Your integrations: `x-signature` as `ts=<timestamp>,v1=<hex>`, the HMAC SHA256 in hex of
  `id:[data.id];request-id:[x-request-id];ts:[ts];` with the secret of the application, the `data.id` query parameter in
  lower case when it is only letters and digits, and a part left out when its value is absent. The documentation does not
  say that a notification asked for through `notification_url` of a preference is signed the same way. If it is not,
  every such notification is refused (403) and settlement stays with the status polling, which is safe. The plugin does
  not check the age of `ts`, because a repeated valid notification only costs one more read. One secret is kept for both
  modes, because the documentation describes one secret per application; Mercado Pago sends no notification for
  payments made with test credentials, so test the webhook with the simulator in Your integrations.
- `GET /v1/payments/{id}` answers one payment with the same members a search result has (`id`, `status`,
  `external_reference`, `currency_id`, `transaction_amount`, `transaction_amount_refunded`, `live_mode`).

## Not implemented

- Saved cards through Customers and Cards (`POST /v1/customers`, `POST /v1/customers/{id}/cards`) and a later charge with
  `POST /v1/payments`. Mercado Pago's documentation says the payer has to enter the card security code again for every
  payment with a saved card ("Mercado Pago does not store this data"), so the host could not renew an invoice without the
  payer, which is the only reason to save a card. Renewals without the payer are Mercado Pago's Subscriptions
  (`preapproval`), a different API and a different host contract. The plugin therefore does not implement
  `IStoredCredentialPlugin`.
- The payer's phone, and every tax id other than a Brazilian CPF (a CNPJ, DNI, CUIT, RUT, RFC and so on). Mercado Pago
  takes the phone as an area code and a number, which the host's single phone text does not give, and the type of a tax
  id depends on the country and is not confirmed for the preference, so nothing is guessed. Pix and boleto prefill
  benefits from them.
- A payment settled by a notification: the webhook only asks the host to read the order, and the status read stays the
  one thing that decides an order is paid. This is the host's rule for every plugin, not a gap.
- More than one currency per plugin. A Mercado Pago seller account belongs to one country (`site_id`) and is paid in that
  country's currency, so a second currency would need a second account; one plugin instance holds one account. The host
  offers Mercado Pago only for invoices in the configured currency. A method choice per invoice such as Pix or boleto and
  a method specific expiry are not carried by `PaymentInstruction`; use the excluded payment types and methods settings.
- Marketplace fees and OAuth based accounts: only needed if resellers need split payments.
- One token setting instead of two plus the mode, and a base on the account read alone: see "Why there are two tokens and a
  mode". It waits for a test account.

## Brand assets

The Mercado Pago name and logo belong to Mercado Pago. The icon in
`src/Innovayse.Hostpanel.Plugins.MercadoPago/assets/icon.svg` is the square app icon that the Mercado Pago website
serves, unchanged, used only to identify the integration. The logo in the images under `design/` and `screenshots/` is
Mercado Pago's own logo as published on its official logo page, with its shapes and colours unchanged. Source: the
download of that page,
`https://http2.mlstatic.com/storage/pog-cm-admin/calm-assets/Logos%20Mercado%20Pago%202025--fb6f16c9.zip`, linked from
`https://www.mercadopago.com.ar/mp/logo-oficial`; the images use
`Uso digital - RGB/SVGs/MP_RGB_HANDSHAKE_color_horizontal.svg`. This plugin is made and published by Innovayse.

## Security

- The access tokens are `Secret` settings, kept out of logs, exception messages, URLs and `ToString`.
- Responses from Mercado Pago are never copied into errors: a failure carries the operation, the HTTP status, Mercado
  Pago's error code and its request id only, the last two only as short identifiers. A transport failure carries no
  inner exception, so the text of the exception that broke is nowhere in the message or in `ToString()`.
- Calls go through the SDK's `PluginHttp`. An answer is accepted only when it finally came from `api.mercadopago.com`
  over https on the default port (`PluginHttp.EnsureFinalHost`), and it is read only up to 4 MiB: the announced length
  is checked first and the stream is counted as it is read. A host of 3.7.0 or later does not follow redirects, so a 3xx
  answer is rejected by its status and no second request is sent.
- Sending a call has a timeout of 30 seconds and reading its answer has another 30, run on the injected clock; a
  cancellation the caller asked for stays a cancellation. A refused or dropped connection is a transport failure.
- Mercado Pago ids are escaped before they are put in a path or a query.
- The token must positively suit the mode before any call is made, and a production-looking token must be shown by its
  account to be the kind the mode needs before a payment is started.
- A refund id that is not one stable visible ASCII token of at most 64 characters is refused before any call.
- The payer is only sent to an `https` address on a Mercado Pago domain.
- Report vulnerabilities privately to Innovayse; do not open a public issue with credentials in it.
