# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.4.0] - 2026-12-03

### Added

- A payment that Mercado Pago reports as `charged_back` (and no payment that took money) is now read as `Reversed`, the state `Hostpanel.Sdk` 3.19.0 adds, instead of a plain decline. The payment has to check out as the order's own, so a charge-back of another order or mode reverses nothing. The host reopens the invoice only after this read.
- The reason Mercado Pago gives for rejecting the newest attempt (`status_detail`, for example `cc_rejected_insufficient_amount`) is mapped to the host's fixed list of failure reasons (`GatewayPaymentStatus.FailureReason`), so the payer is told why in their own language. No Mercado Pago text reaches the payer.
- The gateway implements `IPaymentRefundStatePlugin`. A refund Mercado Pago still processes (`in_process`) is reported as pending and read again until it is approved (completed) or rejected or cancelled (failed), instead of being treated as done at once. A retry of a refund that happened earlier answers the state of that refund.

### Changed

- Built on `Hostpanel.Sdk` 3.19.0 and `minHostVersion` is now 0.12.0, the first host that handles the reversed state and the refund state capability. The manifest states `sdkPackageVersion` 3.19.0.
- README: what is not implemented now says why saved cards (Mercado Pago asks the payer for the security code on every payment with a saved card) and more than one currency (one seller account is one country) are not possible.

## [1.3.2] - 2026-11-25

### Fixed

- The minimum Hostpanel version is now 0.10.0, the first host that ships the plugin SDK this package is built on. The marketplace refused version 1.3.1 because the minimum was lower, so that version was never published.

## [1.3.1] - 2026-11-25

### Changed

- The listing icon is now the brand's official square app icon instead of a wide wordmark, so it stays readable at small sizes and on dark backgrounds.

## [1.3.0] - 2026-11-21

### Added

- A refund reads the payment the host recorded as paid by its transaction id (`GET /v1/payments/{id}`) instead of searching the payments of the order, so there is no doubt about which payment is refunded. A refund without a transaction id, for a payment recorded before the host kept it, still uses the search.
- The payer details the host knows are sent to prefill the checkout page: the email, the name as one text and, for a Brazilian payer, the CPF. The phone and the tax ids of other countries are not sent, because their shape for the preference is not confirmed. None of it is logged.
- The invoice lines of the host become the items of the preference when every line has a whole quantity of at least one and a positive price, there are at most 20 of them, and they add up exactly to the invoice total. Otherwise one item for the whole invoice is sent, as before, so the payer is never charged a different total.
- Setting `expire_at_due_date`. When on, the checkout page of an invoice with a due date stops being payable at that date instead of after the checkout lifetime, and never later than 720 hours from now. It is off by default.
- A signed payment webhook. The manifest declares the `endpoints` capability and the callback route `POST /webhook`, and the new secret setting `webhook_secret` holds the secret of the Mercado Pago application. When the host gives its callback address and the secret is saved, the preference asks Mercado Pago for notifications (`notification_url`). A notification without a valid signature is refused with 403, and a valid one only asks the host to read the order again; the status read stays the only thing that marks an order paid. Without the callback address or the secret nothing changes and no payment is refused.
- English, Russian and Armenian texts for the new settings.
- README: the webhook, the new settings, what is sent about the payer, and the new assumptions to verify with a test account.

### Removed

- The refund overload without a refund id and the random idempotency key it used. The host has called the overload with the refund id since `Hostpanel.Sdk` 3.10.0, and the plugin already requires a host that ships 3.11.0.

## [1.2.0] - 2026-11-21

### Changed

- Built on `Hostpanel.Sdk` 3.11.0. `minHostVersion` is now 0.8.0, the first host release that ships `Hostpanel.Sdk` 3.11.0, because the plugin now calls `PluginMoney`, which an older host does not have.
- The conversion between the host's minor units and Mercado Pago's decimal amounts now uses `PluginMoney` of the SDK, and the plugin no longer keeps the number of decimals of each currency in its own table. The amounts are the same value as before, but the JSON now carries the scale of the currency, so ten pesos and fifty centavos is written `10.50` where it was `10.5`. A currency with no minor unit such as the Chilean peso is still written without a fraction, and an amount that is not a whole number of minor units, is negative or does not fit is still read as unknown.

## [1.1.0] - 2026-11-20

### Added

- The gateway implements `IPaymentCancelPlugin`. An unpaid order is cancelled by moving the expiry of its open checkout pages to now (`PUT /checkout/preferences/{id}`); the pages are found through the preference search by the order reference. An order with a payment that took money or may still take it, or with no page on record, is not cancellable, and an order whose pages have all expired is already cancelled.
- Settings `checkout_lifetime_hours` (1 to 720, default 168) and `expiry_grace_minutes` (0 to 1440, default 60), which replace the fixed seven days of the checkout page and the fixed hour of grace before an unpaid order is declined. The defaults keep the old behaviour.
- Settings `excluded_payment_types` and `excluded_payment_methods` (comma separated ids, sent as `payment_methods.excluded_payment_types` and `excluded_payment_methods`), `max_installments` and `default_installments` (sent as `payment_methods.installments` and `default_installments`), `statement_descriptor` (at most 16 characters) and `binary_mode` (with a warning that it conflicts with Pix and boleto). All are optional and are written to the preference only when set. A value that is not allowed is refused before any call with an error that names the setting.
- English, Russian and Armenian texts for the new settings.
- README: the cancel flow, the new settings, why the mode and the two tokens stay, which inputs of the payment instruction are not read and why, new assumptions to verify with a test account, and the list of what is not implemented and why.

### Changed

- The setting rules moved out of the gateway into `MercadoPagoSettingsReader` (reading and checking), `MercadoPagoModes` and the checkout setting checks in the Domain, so the gateway is the entry point and no longer holds the credential, mode and currency logic. The messages of a refused setting are unchanged.
- `MercadoPagoPreference.HasExpired` takes the grace period as an argument instead of reading a constant.
- Tests for the cancel flow, the new settings, the request body, the end of a preference and the grace period.

## [1.0.1]

Built against `Hostpanel.Sdk` 3.7.0; the pin moves from 3.5.0 to `[3.7.0]`. Nothing changes for the user.

### Changed

- Calls to Mercado Pago go through the SDK's `PluginHttp`. The hand written bounded body read, the check of the final
  host and the hand made deadline are gone. A refused or dropped connection arrives as a `PluginHttpException` with
  `PluginHttpFault.Transport`, and the client maps each fault to its own error kind in one place. The deadline now
  covers the sending of a call and the reading of its answer one after the other. The warning for a broken connection
  no longer names the type of the exception.
- A 3xx answer is rejected by its status and is not followed, as the redirect rule of the SDK says.
- Tests: the redirect rule is tested through `PluginHttpContract.AssertRedirectIsNotFollowedAsync`, and the tests of the
  deleted body read helper are dropped. A connection that breaks while the body of an answer is read is
  now tested with a body stream that throws, and an answer that announces more than 4 MiB is tested with a body that
  must not be read, so dropping the length check fails a test. A refund is tested to read no account, like a status
  read.
- The README lists, among the assumptions to verify in the sandbox, that the kind of account is checked only when a
  payment starts, and says what to check about it.

## [1.0.0] - 2026-11-12

### Added

- First release: a Mercado Pago Checkout Pro payment gateway built on `Hostpanel.Sdk` 3.5.0.
- Start a payment: a checkout preference for one invoice amount, with the order number as the external reference and an expiry seven days after it is made. The payer is sent only to an https address on a Mercado Pago domain.
- Read the status: the payments of the order are searched by external reference. An order is paid only when exactly one payment took money and it is the order's own, of the configured mode, in a known currency and with a positive amount that is exactly a whole number of minor units. Otherwise the status stays pending and a warning is written. Status words are matched exactly as documented. A failed attempt keeps the order pending while the checkout page can still be paid; once every checkout page of the order has expired and no payment can still end in money, the order is declined. A payment refunded in full is declined, as the host contract says.
- Refunds with an idempotency key made from the host's refund id. A refund that already happened is found from the refunded total and not sent again; the id of that earlier refund is read from the refunds of the payment and answered, and when exactly one accepted refund of the amount cannot be found the call throws. A total that cannot be read exactly sends nothing, and a refund id that is not one visible ASCII token of at most 64 characters is refused.
- Decimal amounts are converted exactly: no rounding and no overflow.
- Test and production credentials are kept apart before any call: one token setting per mode, a production token required in live mode, one token in both settings refused, and a production-looking token checked against the account it belongs to when a payment is started (it must be a test user in test mode and must not be one in live mode).
- Failures are sorted into kinds (unauthorized, rate limited, unavailable, rejected, unexpected answer, incomplete list, refund not done, refund unidentified). The error code and the request id of a failure are shown only as short identifiers, and a transport failure carries no inner exception.
- Answers are bounded and checked: each call has a 30 second timeout on the injected clock, an answer is read only up to 4 MiB, an answer that did not finally come from the API host over https is refused, property names are matched with their case, and a list with an empty entry is refused.
- The preference search is read with its own shape (a top level total, not a paging block) and its own completeness check. A checkout page counts as expired only one hour after its expiry, and several payments all refunded in full end an order once its pages have expired.
- No webhook: payments settle through the host's status polling, which reads Mercado Pago's own state each time.
- Settings: mode, test access token, live access token and currency, with English, Russian and Armenian labels.
- Marketplace listing: a cover and three screenshots in `screenshots/` at 1600 by 1000, with their editable sources in `design/`.
- The plugin icon, the cover and the screenshots use the official Mercado Pago logo, with its shapes and colours unchanged.
