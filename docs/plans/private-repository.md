# Plan: making `Babs76/insys` private (Ade, 30 November 2026; before 11 December)

Status: **plan for Ade, nothing changed. Ade, 1 December 2026: after 11 December.** Sources were read on 30 November 2026.
- **Read:** only github.com/pricing; this session's network blocks docs.github.com.
- **Unconfirmed, and marked so:** some plan details, and the self-hosted runner charge. The per-minute rate was checked on 4 December 2026 (below).

## The constraint
- **What GitHub says.** The pricing page's "Environment protection rules" row reads "Public repositories" for Free and Team, and "Included" for Enterprise. The `preview` Environment's required reviewer must not be lost.
- **What the gate really holds on.** Sessions push to main, so any check inside the repository can be edited away. The reviewer is Ade's own account, and the runs are started under it. The gate holds only because the sessions can't call GitHub's approval endpoint as Ade:
  - cloud sessions are behind a proxy that refuses some API paths (it refused reading the environments on 30 November; the approval endpoint wasn't tested);
  - a session on Ade's Mac with Ade's `gh` login has no such proxy.

## Option 1: GitHub Enterprise
- **Price:** $21 per user per month (github.com/pricing, 30 November 2026). The page doesn't say whether billing is monthly or annual, or whether there's a seat minimum.
- **Required reviewers on private repositories:** "Environment protection rules: Included" for Enterprise on the pricing page. The docs page wasn't read.
- **Included Actions minutes:** 50,000 a month.
- **What changes:**
  - **An organisation, probably.** The page describes an "Enterprise Account to centrally manage multiple organizations"; that a personal account can't hold Enterprise is an inference. If so, the repository is transferred (`<org>/insys`; GitHub redirects old git URLs, not confirmed here).
  - **The console image** moves to the organisation's ghcr namespace: re-push, re-pin, and a new pull token and `PREVIEW_CONSOLE_PULL_USER`.
  - **Secrets and variables:** check whether they survive the transfer.
- **The Mac gap above remains.**

## Option 2: a separate public deployment repository
- **Contents:** the Preview workflow, `deploy/` (chart, `preview.sh`, Keycloak and OpenBao scripts, theme, backup files) and `deploy/helm/tests`. No source.
- **Images:** today `preview.sh` builds `insys-api` and `insys-migrator` on the runner from the checkout (line 192), and the seed-based actions run `dotnet tools/Insys.Seed` from it. Instead:
  - `insys`'s private CI builds `insys-api`, `insys-migrator` and a seed-tools image on each main commit and pushes them to private ghcr packages;
  - the deployment repository pins them by digest and pulls them with the read-only token already used for the console;
  - the seed-based actions run the seed-tools image.
- **Secrets:** `HCLOUD_TOKEN`, the SSH keys, the alert address and the pull token, plus the variables, are re-entered by Ade in the new repository's `preview` environment.
- **Each upgrade takes two steps:** an `insys` merge publishes images, then a pin commit in the deployment repository, whose run waits for Ade.
- **What it exposes publicly (as today, without code):**
  - the operating procedure: actions and guards, server hardening, Keycloak realm settings, OpenBao start-up, backup and restore;
  - the chart's services, ports and variable names;
  - the generic test account names;
  - image digests;
  - **public run logs and summaries**, as today.
- **The Mac gap remains.**
- **Cost:** about the same as option 3, because the `insys` CI, almost all the minutes, is billed either way.

## Option 3 (recommended): a safeguard outside GitHub
- **How it works:** the Preview actions run from Ade's own machine with an SSH key held on a hardware security key that needs a touch (OpenSSH `sk-ssh-ed25519`).
  - `PREVIEW_SSH_KEY` is removed from GitHub, and the server accepts only that key.
  - `HCLOUD_TOKEN`, which can rebuild the server, is kept only on Ade's machine.
- **Why it's as strong:** no session can press the key, and editing the repository doesn't bypass it. It closes the Mac gap.
- **Costs:** a security key if Ade has none, and runs leave Actions, so logs are local. Sessions still prepare and check; Ade runs.
- **Fits with:** `insys` going private on the current plan, provided environment secrets work for private repositories on it. The pricing page says "Public repositories" for Free and "Included" for Team, so Ade's plan needs confirming.

## Option 4 (Ade, 1 December 2026): a self-hosted runner for CI, with option 3 for the Preview
- **What:** a dedicated server, separate from the Preview server, runs GitHub's self-hosted runner for `ci`, `deployment-smoke`, `full-seed`, `assist-eval` and `cloud-tests`. The Preview's actions stay on Ade's machine with the hardware key (option 3), so the CI runner holds no Preview credential.
- **Cost:** no GitHub-hosted per-minute charge for those workflows; the server's monthly rent instead.
  - **Not confirmed here:** GitHub announced a small per-minute platform charge for self-hosted runners, and I can't read docs.github.com to check whether, or when, it applies.
  - **Not looked up:** the server's price. Ade's Preview already rents from Hetzner.
- **Sizing:** from the 14 days measured, CI used about 13,400 job-minutes a day, about 9 jobs running at any moment on average, more at merge time. Each integration and end-to-end job starts its own PostgreSQL container.
  - **Suggested start:** a server with 16 or more cores and 64 GB of memory, running 6 to 8 runners at once.
  - **The trade-off:** runs would take longer than on GitHub's parallel fleet. The CI's shard counts would be set to the runner count.
- **Security:**
  - **Only after the repository is private.** A self-hosted runner on a public repository runs code from anyone's pull request.
  - **Runners:** each is ephemeral (one job, then a clean start, GitHub's `--ephemeral` registration) and runs as an unprivileged user with Docker. The server is updated and firewalled like the Preview server.
  - **Secrets:** none of the deployment secrets are on it.
- **Changes:** `runs-on:` in the five workflows, with a label for the new runners; the runner's set-up as a script in `deploy/`; and a note in `docs/handover-backend.md`. GitHub-hosted runners stay as the fallback if the server is down: one line to switch back.
- **What it doesn't change:** the Preview's approval. That's option 3's hardware key.

## Actions cost once private
Measured from the Actions API for 16 to 30 November (14 days plus 1.5 hours): 590 runs and 11,863 jobs, all on `ubuntu-latest`. Each job is rounded up to the minute.

| Workflow | Minutes |
|---|---|
| ci | 180,830 |
| deployment-smoke | 3,095 |
| assist-eval | 2,518 |
| preview | 413 |
| full-seed and cloud-tests | 133 |
| **Total** | **186,989** |

This includes cancelled and repeated runs. Scaled to 30 days: about 400,700 minutes.

**The rate (checked 4 December 2026): $0.006 a minute for a Linux 2-core x64 runner, down from $0.008 on 1 January 2026.** Read through a web search's results, which quote GitHub's runner pricing reference (docs.github.com/en/billing/reference/actions-runner-pricing), GitHub's pricing calculator and github/roadmap issue 1196 (Linux 2-core $0.008 to $0.006, -25%). docs.github.com itself is still blocked from the cloud session, so the page wasn't read directly; a third-party price list checked on 7 November 2026 gives the same rate. The included minutes weren't confirmed again.

| Plan | Included | At $0.006 |
|---|---|---|
| Pro or Team | 3,000 (Team, from the pricing page; Pro not listed) | (400,700 - 3,000) × $0.006 ≈ $2,390 a month |
| Enterprise | 50,000 | (400,700 - 50,000) × $0.006 ≈ $2,100 a month plus the seat |

**Self-hosted runners (option 4):** GitHub announced a $0.002-a-minute platform charge on self-hosted runner minutes from 1 March 2026, then said it was postponed. Whether it is in effect now wasn't confirmed. If it is, option 4's CI at today's volume would cost about 400,700 × $0.002 ≈ $800 a month, besides the server. Check GitHub's billing page before choosing option 4.

`insys-console` is already private, so it may already use some of the included minutes.

The lever is the CI itself: a self-hosted runner, or full integration runs only for merge candidates. Either is a separate decision.

## What else breaks, whatever the option
- **The console CI's live job** clones `https://github.com/Babs76/insys.git` without credentials (`insys-console/.github/workflows/ci.yml`, line 103). It needs a read-only token in the `BACKEND_ORIGIN` secret.
- **The laptop's mirror** (`~/.cache/insys-console/backend-origin.git`) needs credentials to fetch, and so do `contracts:sync` and the live runs.
- **The registry:** the console package is already private and pulled with a token. Option 1 changes its namespace; option 2 adds three packages.
- **Codespaces:** none configured (no `.devcontainer`).
- **Cloud sessions:** they clone through the Claude GitHub App, which must cover `insys` once private. `insys-console` is already private and works, so it probably does. Check in the first session after the switch.
- **Not affected:** Pages off, no forks, no branch protection. Rulesets couldn't be read; the proxy refused.

## Steps for options 3 and 4, after 11 December
1. Ade confirms the plan supports environment secrets for private repositories.
2. A key is generated on the hardware key and installed on the server. The old key is removed from GitHub and the server.
3. `preview.sh` gets a local mode: the same actions, the lock and the run record, run from Ade's machine.
4. The console's `BACKEND_ORIGIN` secret and the laptop mirror get a read-only token.
5. Ade makes the repository private.
6. The first cloud session after that checks it can still clone `insys`.
7. Option 4: rent the CI server, install ephemeral runners, move the five workflows' `runs-on:` to it, and keep GitHub-hosted runners as the fallback.
