# Deployment comparison: local compose vs two cloud options

PayLink today: API + SQL Server + mock billers, started by `docker compose`, redeployed by the pipeline on a team laptop.

Money figures are rough monthly estimates for a small setup, to show the order of magnitude. Check the provider's pricing calculator before relying on them.

| | **A. Local (compose on a team laptop)** | **B. Cloud virtual machine** (one VM running the same compose file) | **C. Managed container service + managed database** |
|---|---|---|---|
| Cost | Close to zero (electricity, the laptop already exists) | About 15 to 40 USD: one VM with 2 vCPU and 4 to 8 GB RAM, a disk, a public IP. SQL Server runs in a container on the same VM | About 60 to 200 USD or more: containers billed per CPU and memory, plus a managed SQL database, which is usually the biggest line |
| Scaling | None. One machine, one API container. The 100 payments/second target is measured here | Vertical: a bigger VM. Horizontal needs a load balancer and a second VM, and the database must move off the VM first | Horizontal and automatic: more API replicas on load, database scaled separately. Needs the API to be stateless and the background workers to run in one place or use the broker |
| Availability | Off when the laptop is off or the network drops. No redundancy | One VM is one failure point. The provider can restart it, but there is downtime | Health-checked replicas restart by themselves, the database offers backups and optional standby. Best of the three |
| Deployment effort | Already done (`scripts/deploy.sh`) | Small: copy the compose file, run the same script over SSH from the pipeline | Largest: container registry, service definitions, secrets store, database migration plan, networking |
| Risks | Data loss if the disk fails (no backups), laptop is also a dev machine, no real security boundary | Patching the OS and Docker is our job, the database sits next to the app, backups are ours to set up, exposed ports need a firewall | Cost surprises, provider lock-in, more moving parts to learn, secrets and network rules to get right |
| Fits | Course project, demo, development | A small real launch with low traffic | A real payment system: money, regulators, peak days at the end of the month |

**Recommendation:** keep A for the course. For a real launch, go to C: the brief says PayLink holds customers' money and must survive the busiest day of the month. B is the cheap middle step if the team is small and traffic is low.
