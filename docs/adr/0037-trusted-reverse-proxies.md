# 0037. HTTPS through a customer-chosen reverse proxy

- **Status:** Accepted, 2026-12-23. Implemented in Phase 2.5
- **Related:** ADR 0028; DEPLOYMENT.md §7.7; CONFIGURATION.md §7.3; SECURITY.md

## Context

ADR 0028 requires HTTPS outside local development. Customers host OpsPilot themselves, and many already run nginx, Traefik or a cloud load balancer that holds their certificates.

Behind a proxy, the API sees every request as plain HTTP from the proxy's address. The proxy passes on the original details in two headers: `X-Forwarded-Proto` (was it HTTPS) and `X-Forwarded-For` (the client's address). The API uses the first to refuse plain HTTP, and the second for rate limits and audit records. Any sender can write these headers, so the API must know whose to believe.

## Decision

- OpsPilot ships no reverse proxy. Any proxy that sends the two headers works, without code changes. DEPLOYMENT.md §7.7 has an example with Caddy.
- ASP.NET Core's forwarded headers middleware reads the headers. They count only when the connection comes from an address in `ReverseProxy:TrustedProxies` or a range in `ReverseProxy:TrustedNetworks`.
- Both lists are empty by default, and then the headers are ignored. The framework would trust every sender in that case, so OpsPilot switches the middleware off.
- Startup fails on an invalid address, on a range that covers every address, and on the `ForwardedHeaders_Enabled` setting, which trusts every sender.
- Outside Development, a request that did not arrive over HTTPS gets `400`, not a redirect. Health endpoints are exempt.

## Alternatives considered

- **Ship a proxy in `docker-compose.yml`.** Rejected as the default: it needs a domain and ports 80 and 443, and it duplicates what many customers have. It can still be added as an optional Compose file.
- **Let the API hold the certificate.** Rejected: customers would manage certificates and their renewal inside OpsPilot.
- **Trust the headers from every sender.** Rejected: any client could claim HTTPS and invent a new address for each password guess.
- **Prove the proxy's identity with a client certificate.** Stronger than an address check, but harder to set up. Not needed while the network between proxy and API is private.

## Consequences

- Customers must provide HTTPS themselves before anyone can sign in.
- **Everything at a trusted address is believed.** A machine or container in a trusted range that can reach the API directly can claim HTTPS and fake client addresses. That defeats the per-address rate limits and puts false addresses in the audit records. It does not sign anyone in: passwords, sessions, workspace checks and the per-account lockout do not depend on these headers.
- To keep that risk small:
  - Prefer `TrustedProxies` with the proxy's exact address.
  - Use `TrustedNetworks` only when the proxy's address changes, as with an AWS load balancer. Use its smallest subnets, run nothing else in them, and let a firewall or security group admit only the load balancer to the API.
  - Do not publish the API's port beyond the proxy.
- The proxy must set the protocol header itself, not pass on a value from the client.
- CloudFront removes `X-Forwarded-Proto` and reports the protocol in `CloudFront-Forwarded-Proto`. `ReverseProxy:ProtocolHeader` chooses between these two names and accepts no other (added 2027-01-02). The rule about trusted senders is the same.
- One proxy is expected by default. Behind a CDN and a load balancer, set `ReverseProxy:ForwardLimit` to 2 and list both (added 2026-12-24). Reading stops at the first address that is not listed, so extra entries a client writes into the header are ignored.
