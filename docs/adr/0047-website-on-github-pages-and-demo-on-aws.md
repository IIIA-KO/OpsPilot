# 0047. The website is on GitHub Pages, and the hosted demo is a trial on AWS

- **Status:** Accepted, 2026-12-30. The code is part of Phase 8. Nothing has been published or created in AWS yet
- **Related:** DEPLOYMENT.md §8; CI_CD.md §6, §11 to §16; D-47, D-48, D-55; ADR 0044, 0045, 0046

## Context

The demo that visitors see already runs in their browser, as part of the website (ADR 0045). A server is therefore not needed to show OpsPilot. It is needed to prove that OpsPilot runs on AWS and that a deployment can be repeated. Running it all the time costs about 63 US dollars a month before tax.

## Decision

- **The website is published to GitHub Pages** from this repository after each change on `main`. It costs nothing. It lives in a folder of the address (`/OpsPilot/`), so the build takes the folder from `SITE_URL`.
- **The AWS demo is created, tested and removed again.** Nothing in it must survive: the recordings are part of the images. There is one environment and no staging.
- **Terraform has two parts.** `deploy/terraform/base` stays: the storage for the state, the image registries, the access of GitHub and the budget alert. `deploy/terraform/demo` holds everything that costs money by the hour.
- **Two workflows, both started by hand.** One creates or removes the setup, one deploys a version. Each has its own GitHub environment with an approval and its own AWS role. The first shows its plan and asks again before it applies exactly that plan.
- **The visitor's way in is CloudFront,** because its address comes with a certificate and no domain is needed. It reaches a private network load balancer inside AWS, so the load balancer has no public address.
- **The API trusts only the networks of the load balancer,** where nothing else runs. CloudFront appends the visitor's address to `X-Forwarded-For`, and the API takes the last entry (`ForwardLimit` 1). Addresses that a visitor invents come before it and are ignored. CloudFront removes `X-Forwarded-Proto`, so the API reads `CloudFront-Forwarded-Proto` (ADR 0037; corrected 2027-01-02 after the first deployment refused every request).
- **The containers have public addresses but accept nothing from the internet.** They need them to fetch images and secrets.
- **Passwords are created by Terraform but never written to its state.** Only the start of a container reads them. The programs in the containers have no access to AWS.
- **A deployment prepares the database in one task** with three steps: create the roles, migrate, load the recordings. If one fails, the old version keeps running.
- **A deployment needs passed checks and images without critical findings.** If Amazon cannot scan the system of an image, the deployment warns and continues. Older versions can be deployed the same way, which is how to go back.

## Alternatives considered

- **Leave the demo on all the time.** Rejected by the owner: the website shows the same recordings for free.
- **An application load balancer.** Rejected: it adds the address of CloudFront to `X-Forwarded-For`, so the API would have to trust the addresses of CloudFront as well.
- **A public load balancer that accepts only CloudFront.** Rejected: any CloudFront customer could reach it.
- **A NAT gateway or VPC endpoints instead of public addresses.** Rejected: each costs more than the containers.
- **CloudFront and S3 for the website.** Rejected: more to run and to pay for the same result.
- **A staging environment.** Rejected: for one developer and a demo without data, the trial itself is the test.

## Consequences

- Traffic between CloudFront and the containers is HTTP inside the network of AWS. A demo with real data would need its own domain and certificate there.
- A new API container has new keys for its cookies, so a deployment signs visitors out. They sign in again with one click.
- The role for the setup is powerful (`PowerUserAccess`). It cannot create roles beyond a fixed limit or change `base`, but it reaches everything else in the AWS account, so the account should hold nothing else.
- Whoever controls the role for deployments can start a container that reads every secret of the demo.
- AWS itself accepts only workflows of `main`. The approval is a setting of the GitHub environments, so they must exist before the roles do.
- GitHub Pages cannot send security headers of our choice. The website has no accounts and no forms.
- The database image is built for one AWS region, because it contains the certificate of that region.
