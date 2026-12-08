# ADR-0016 — Support stays community-only through GitHub under MIT

**Status:** Accepted · **Date:** 2026-12-08 · **Review:** 2027-06-30

## Context

Jeninnet.CQRS is published under the MIT licence with no licence key, no activation, and no
commercial edition. The project has no staffed support organisation, no 24/7 on-call rotation, no
contractual response target, and no legal entity promising indemnity or breach remedies.

Adopters may still need help. The project already provides documentation, package READMEs, samples,
and public GitHub issue tracking. Those channels are sufficient for a community-supported library,
but they are not a commercial service-level agreement (SLA). Without a written boundary, a public
issue can be mistaken for a guaranteed support contract, and a feature request can be mistaken for a
committed roadmap item.

The 2026-12-06 peer audit records commercial support/SLA as an adjacent-platform row. The project
needs a decision that keeps the MIT/no-key promise and sets honest expectations for response,
security reports, and third-party commercial alternatives.

## Options

| Option | Benefits | Costs / risks |
|---|---|---|
| 1. Sell a paid support/SLA product | Dedicated response targets; possible revenue | Requires staff, on-call, legal terms, insurance, and a support organisation; changes the project's economics; creates a commercial edition next to MIT |
| 2. Dual-license or add a paid key | Monetises advanced capability | Breaks the MIT/no-key promise; fragments the package set; adds licence enforcement and contributor complications |
| 3. Community-only support through GitHub under MIT | Keeps the licence and package set simple; public answers help everyone; no hidden support contract | No guaranteed response or fix time; feature requests are reviewed, not promised; adopters with an SLA need another provider |
| 4. Refer adopters to third-party commercial support | Preserves MIT; adopters can buy the SLA they need | No endorsement or quality control; the project cannot guarantee the third party's response |

## Decision

Adopt **option 3**. Jeninnet.CQRS remains **MIT, no-key, and community-supported**.

The official support surface is:

- **GitHub Issues** for bug reports, usage questions, and feature requests. Search existing issues
  first and include a minimal reproduction, expected behavior, package version, target framework,
  and relevant logs without secrets.
- **GitHub feature requests** for new capabilities. A request is reviewed on its merits; it is not a
  commitment to implement, schedule, or ship.
- **GitHub Security Advisories / private vulnerability reporting** for suspected security issues.
  Do not open a public issue for a vulnerability.
- **Documentation, package READMEs, and samples** as the first line of support.

There is **no paid support product, no SLA, no guaranteed response time, no guaranteed fix time, no
24/7 channel, no private support inbox, and no commercial endorsement** from this project. GitHub
Discussions, if enabled, is community conversation, not a support contract.

Security fixes follow the public support policy: the current and previous major versions. The
project makes a best-effort response; it does not promise a particular resolution date.

Adopters who require a contractual SLA, named contacts, indemnity, or 24/7 coverage should contract
a third-party consultancy or vendor. That relationship is between the adopter and that provider; it
does not change the MIT licence, the package contents, or this project's support boundary.

## Consequences

- The licence, package set, and runtime behaviour are unchanged.
- The peer matrix records commercial support/SLA as a deliberate boundary, not a missing feature.
- Issue and feature-request volume is handled on a best-effort basis; maintainers may close,
  consolidate, or defer requests without creating an SLA.
- Security reports stay private until a fix or advisory is ready.
- No commercial partnership, reseller agreement, or support endorsement is created by this ADR.
- Teams that need an SLA can still adopt the library under MIT and buy support elsewhere.
- The [support guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/.github/SUPPORT.md),
  [security policy](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/.github/SECURITY.md), and
  [contributing guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CONTRIBUTING.md)
  must agree with this boundary.

## Revisit trigger

Review by **2027-06-30**, or earlier when any of these occurs:

- two or more production adopters require a paid SLA and a named maintainer or company is prepared
  to provide it with legal terms and staffing;
- a security incident requires a dedicated response team or contractual notification process;
- a commercial entity offers to fund support without changing the MIT licence or package set;
- the project changes its licence or introduces a commercial edition, which requires a separate ADR;
- a peer's commercial support model materially changes adopter expectations.

Any paid support or SLA proposal requires a new decision record. It must not be introduced by
editing this ADR or by changing the support page alone.

## References

- `CQRS-119` commercial support boundary decision
- [Support guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/.github/SUPPORT.md)
- [Security policy](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/.github/SECURITY.md)
- [Contributing guide](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/CONTRIBUTING.md)
- [Licence](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/LICENSE)
- [Roadmap](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/ROADMAP.md)
