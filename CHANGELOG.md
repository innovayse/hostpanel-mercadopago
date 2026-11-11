# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-11-12

### Added

- First release: a Mercado Pago Checkout Pro payment gateway built on `Hostpanel.Sdk` 3.5.0.
- Start a payment: a checkout preference for one invoice amount, with the order number as the external reference. The payer is sent only to an https address on a Mercado Pago domain.
- Read the status: the payments of the order are searched by external reference. An order is paid only when exactly one payment took money and it is the order's own, of the configured mode, in a known currency and with a positive amount that is exactly a whole number of minor units. Otherwise the status stays pending and a warning is written. A failed attempt is pending, never declined, because the payer can pay again on the same page.
- Refunds with an idempotency key made from the host's refund id. A refund that already happened is found from the refunded total and not sent again, a total that cannot be read exactly sends nothing, and an empty refund id is refused.
- Decimal amounts are converted exactly: no rounding and no overflow.
- Test and production credentials are kept apart before any call: one token setting per mode, a production token required in live mode, and one token in both settings refused.
- No webhook: payments settle through the host's status polling, which reads Mercado Pago's own state each time.
- Settings: mode, test access token, live access token and currency, with English, Russian and Armenian labels.
- Marketplace listing: a cover and three screenshots in `screenshots/` at 1600 by 1000, with their editable sources in `design/`.
- The plugin icon, the cover and the screenshots use the official Mercado Pago logo, with its shapes and colours unchanged.
