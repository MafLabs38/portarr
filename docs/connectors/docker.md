# Docker connector

Reads containers, their healthcheck, their live CPU and memory usage, and their logs from the Docker Engine API. **Read-only**: Portarr only sends GET requests (D-31).

## Recommended: a read-only socket proxy

Never expose the Docker socket itself over the network. Run [docker-socket-proxy](https://github.com/Tecnativa/docker-socket-proxy) on each Docker host, allowing containers only:

```yaml
services:
  socket-proxy:
    image: tecnativa/docker-socket-proxy:v0.4.2
    restart: unless-stopped
    environment:
      CONTAINERS: 1   # list, inspect, stats, logs
      INFO: 1         # optional: host CPU count and memory for the Infrastructure page
      IMAGES: 1       # optional: the names of the images, for containers created from an image id (see below)
      POST: 0         # no writes
    volumes:
      - /var/run/docker.sock:/var/run/docker.sock:ro
    ports:
      - "2375:2375"   # reachable from Portarr only (firewall, or a private network)
```

> **What `CONTAINERS=1` gives away**: every GET under `/containers`, including `inspect` (environment variables, so secrets), logs and container file exports. Treat port 2375 as sensitive as the secrets of every container on the host: bind it to one interface and allow only Portarr's host (firewall rule, or a private Docker network shared with Portarr so nothing is published at all). Pin the proxy image by digest in production.

> **Until authentication exists (C2)**: `GET /api/v1/workloads` lists every container of every environment (names, images, state) to anyone who can reach Portarr. Do not expose Portarr directly: put it behind your reverse proxy's authentication (forward auth, OIDC, basic auth) or keep it on a private network meanwhile.

Then declare the environment in the catalog:

```yaml
environments:
  - { id: server-1, name: Server 1, docker: { url: "http://server-1:2375" } }
```

## Behind a reverse proxy

`docker.url` may carry a base path (a reverse proxy serving the API under `/docker/`).

## Local Docker

When Portarr runs on the Docker host itself, it can use `unix:///var/run/docker.sock` directly, but avoid it outside a disposable test setup: mounting the socket with `:ro` does not restrict the Docker API. Whoever holds the socket can start a privileged container, so a direct mount gives root-equivalent access to the host. Run the socket proxy next to Portarr instead (`docker: { url: "http://socket-proxy:2375" }` on a private Docker network).

## What it provides

| Data | Endpoint used | Refresh |
|---|---|---|
| Containers, state, healthcheck, Compose project, mounts (bind mounts and named volumes: where their data lives, V3) | `GET /containers/json?all=true` | every 15 s |
| The name of the image of a container created from an image id (optional, `IMAGES=1`) | `GET /images/json` | when such a container is listed, at most every 5 min |
| CPU (cores) and memory (without page cache) | `GET /containers/{name}/stats?stream=false` | on demand, every 5 s on the container page |
| Logs (stdout/stderr, timestamps) | `GET /containers/{name}/logs?follow=true` | live (server-sent events) |
| The TTY flag of a container (to read its logs; a read-only socket proxy that allows the container list and logs allows this too) and, on a host that declares a GPU exporter, whether it was created with the NVIDIA runtime or a GPU device request (D-120) | `GET /containers/{id}/json` | on demand; the GPU part once per container, at most 20 per pass |

## Containers created from an image id

A tool that resolves an image before it creates the container (Terraform's Docker provider, for one) creates it from the image id, and the engine then lists the container with `sha256:…` in place of the name of its image. Such an image has no version to compare and cannot be scanned (reason `image-id`).

When a container is listed that way, Portarr reads the list of images of the host (`GET /images/json`, kept five minutes) and shows the name the host knows the image by: a version tag when it has one, else any tag, else the repository and digest it was pulled by. The update check and the vulnerability scan then work as for any other container.

This needs `IMAGES=1` on the socket proxy. It allows every GET under `/images` and no write with `POST=0`. That adds a second kind of read to what `CONTAINERS=1` gives away: the layers, the history and the export of every image of the host, so a secret baked into an image at build time can be read there. Portarr itself only asks for `/images/json`; a proxy that filters by path can allow that one alone. A container created after the last reading shows its image id for up to five minutes. Without it the proxy answers 403 and nothing changes: the containers keep their image id. An image that was removed from the host while its container still runs has no name left and keeps its id too.

## Machine card (Infrastructure)

A Docker environment is one machine on the Infrastructure page (D-54). Every 3 s Portarr takes a one-shot stats sample of each running container (`GET /containers/{id}/stats?stream=false&one-shot=true`, 4 at a time: about 0.1 s for 40 containers) and measures CPU between two samples. The machine's usage is the **sum of its containers**, labelled "Containers" (D-57): Docker does not see the host's own processes, VMs or page cache. Its capacity (cores, memory) comes from `GET /info` when the proxy allows `INFO=1`, else from the containers' stats (online CPUs, and the memory limit of an unlimited container, which is the host's memory).

Host-level usage comes from the host's node_exporter ([node-exporter.md](node-exporter.md), D-72); without one, the machine shows the sum of its containers.
