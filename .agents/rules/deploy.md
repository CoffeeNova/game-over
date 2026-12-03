---
paths: "deploy/**, build/**, .github/**, **/Dockerfile, **/docker-compose*.yml"
---

# Deploy and build rules

- Images: multi-arch (`linux/amd64`, `linux/arm64`), non-root user, pinned base image digests, minimal runtime images.
- GitHub Actions: pin every action by full commit SHA with a version comment (`uses: actions/checkout@<sha> # v7.0.1`); least-privilege `permissions`.
- Only Caddy exposes ports publicly. PostgreSQL stays on the internal Docker network.
- Secrets only from the environment file on the host or CI secrets. Never in images, compose files, or the repository.
- Keep the stack portable: Azure-specific items only in `deploy/azure/`. Cloud-init and compose must run on any Linux VM.
- Memory limits on every container; the whole stack must fit a 1 GiB VM with swap.
- Any change that affects monthly cost updates `docs/architecture/cost-model.md`.
