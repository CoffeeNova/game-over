---
paths: "deploy/**, build/**, .github/**, **/Dockerfile, **/docker-compose*.yml"
---

# Deploy and build rules

- Images: multi-arch (`linux/amd64`, `linux/arm64`), non-root user, pinned base image digests, minimal runtime images. Dockerfiles live in `deploy/docker/<image>.Dockerfile`, built from the repository root.
- Image scan: Grype in `.github/workflows/images.yml` fails on any critical finding. An entry in `build/vulnerability-ignores.yaml` needs the owner's explicit approval; never add one on your own. Each entry names the vulnerability ID and package, with a reason and an advisory link.
- GitHub Actions: pin every action by full commit SHA with a version comment (`uses: actions/checkout@<sha> # v7.0.1`); least-privilege `permissions`.
- Pipelines: every job and every step has an explicit `name` that says what it does in plain words (`Check out repository`, `Unit tests`), so a reader of the run log knows what is running or ran without opening it. Never rely on default names (`Run actions/checkout@<sha>`, the job ID, the command line).
- Only Caddy exposes ports publicly. PostgreSQL stays on the internal Docker network.
- Secrets only from the environment file on the host or CI secrets. Never in images, compose files, or the repository.
- Keep the stack portable: Azure-specific items only in `deploy/azure/`. Cloud-init and compose must run on any Linux VM.
- Memory limits on every container; the whole stack must fit a 1 GiB VM with swap.
- Any change that affects monthly cost updates `docs/architecture/cost-model.md`.
