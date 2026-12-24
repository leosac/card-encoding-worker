# Card Encoding Worker [![Build Status](https://github.com/leosac/card-encoding-worker/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/leosac/card-encoding-worker/actions/workflows/build.yml)
An autonomous (ASP.NET Core) server to generate APDU commands for RFID cards (MIFARE DESFire, MIFARE Ultralight C, ...) following customly defined templates.

It can be used as a standalone microservice and is maintained/distributed as a core component of [Leosac Credential Provisioning](https://leosac.com/credential-provisioning/) solution.

# Run

## From source
 * Install ASP.NET Core Runtime 10.
 * `git clone https://github.com/leosac/card-encoding-worker.git`
 * Build the full solution CredentialProvisioning.Encoding.sln
 * Run CredentialProvisioning.Encoding.Worker.Server project

## With Docker
 * Install [Docker](https://docs.docker.com/engine/install/)
 * `docker pull leosac/leosac-card-encoding-worker:snapshot`
 * Create local directory /var/local/lcew/repo, if permanent caching will be enabled later on
 * Create local file /var/local/lcew/[appsettings.Production.json](https://raw.githubusercontent.com/leosac/card-encoding-worker/main/CredentialProvisioning.Encoding.Worker.Server/appsettings.Production.json)
 * `docker create --name leosac-cew --init -p 80:5100 -v /var/local/lcew/repo:/data/repository /var/local/lcew/appsettings.Production.json:/app/appsettings.Production.json leosac/leosac-card-encoding-worker:snapshot`
 * `docker start leosac-cew`

## On Kubernetes (Helm)
The chart `charts/cps-encoding-worker` runs a worker provisioned by its team's bundle (see *Provisioning* below). The server's team page (Workers tab, *Run it yourself*, Kubernetes) gives the values to use:
 * `helm install cps-worker-rfid ./charts/cps-encoding-worker -f values.yaml`
 * `provisioning.server`, `provisioning.token`, `apiKey` (the one saved on the team page) and `secretKey` (the worker's JWT secret, at least 32 characters) are required, or `existingSecret` naming a secret with the keys `provisioning-token`, `api-key`, `jwt-key` (and `signing-key.pem` with `provisioning.signingKeyInExistingSecret`).
 * `provisioning.publicKey`: the server's bundle signing key (PEM), to check the bundles.
 * The server must reach the worker over HTTPS: enable `ingress` (with `ingress.host` and a TLS secret) or put it behind your own proxy, then save that address on the team page.
 * The pod runs as a non-root user without privileges (`podSecurityContext`, `securityContext`); readers stay on the production clients (`Options__ReaderType` = Remote, the default).

## Using MSI package (Windows only)
 * Install latest MSI package
 * Start Leosac.EncodingWorker service (Leosac Credential Provisioning Encoding Worker Service)

## Manual snapshots

Once the Snapshot workflow is present on the default branch, run it from GitHub Actions and select the branch to build. Leave the optional `version` field blank to derive the version from `ProductReleaseVersion` in that branch's `Directory.Build.props`, preserving its numeric version and adding the UTC date and run number (for example `1.27.0` becomes `1.27.0-snapshot.20261203.57`). To override only the numeric prefix, enter `major.minor.patch`, such as `1.28.0`; the workflow does not increment it and still appends `-snapshot.<YYYYMMDD>.<run number>` (for example `1.28.0-snapshot.20261203.57`). Do not include `v`, a prerelease suffix, or build metadata in the override.

The `append-run-number` checkbox is enabled by default. Disable it to omit the final run number (for example `1.28.0-snapshot.20261203`), reusing the same MSI filename and Docker tag for subsequent runs that UTC day. FTP replaces the existing MSI if the server permits rename-overwrite, and Docker replaces the tag. NuGet packages cannot be overwritten: an already-published daily version is skipped and retains its original contents; keep the checkbox enabled when you need a fresh package for every run.

The workflow publishes the contracts package to GitHub Packages and pushes `leosac/leosac-card-encoding-worker:<version>` to Docker Hub. It does not update the `snapshot` or `latest` Docker tags, publish to nuget.org, or create a GitHub Release. The MSI filename includes the snapshot version, while its Windows Installer product version remains the numeric `ProductReleaseVersion` from the selected branch.

Publishing uses the `publish` environment; configure its approval and branch protection rules, allowing the branches from which snapshots may be published. Configure its `DOCKERHUB_USERNAME` variable and `DOCKERHUB_TOKEN` secret. NuGet, FTP, and Docker publication jobs wait for the build and any required signing to succeed before requesting environment approval. Docker publication is enabled by this repository's `docker: true` setting; each publishing job uses the protected environment.

Snapshots from `main` and tag release promotions sign the Windows worker EXE and `CredentialProvisioning.Encoding*.dll` assemblies with Azure Artifact Signing, rebuild the MSI using those signed files, and sign the MSI. Other-branch snapshots publish the original unsigned binaries and MSI. NuGet packages and third-party binaries are not re-signed. Configure the repository-level Azure variables, certificate profile signer role, and federated branch credential described in the [shared signing documentation](https://github.com/leosac/github-actions#code-signing-azure-artifact-signing). Failed signing blocks publication rather than falling back to unsigned artifacts. The original build's unsigned artifacts remain available separately.

Build, snapshot and promotion settings are maintained in `.github/workflow-config.json` and loaded by the shared `load-config.yml` workflow. The installer uses `"signed-files": "all"`, so the shared signing workflow verifies that the rebuilt MSI embeds every staged file selected by the signing patterns. When adding an application assembly, update the signing patterns and WiX file sources as needed. Snapshot runs load the configuration from the selected branch, which must contain the configuration; promotion loads it from the caller workflow's branch, while the installer is rebuilt from the verified release commit. Snapshot-specific installer properties preserve versioned filenames.

The MSI is also uploaded over FTPS to `/snapshots` beneath the FTP user's root directory. Configure `FTP_HOST` and `FTP_USERNAME` as `publish` environment variables, `FTP_PASSWORD` as an environment secret, and optionally `FTP_PORT` as an environment variable (default 21).

# Configuration
Configuration is done through appsettings.json file and environment specific appsettings.Production.json file which would override settings if defined.

## Provisioning from Leosac Credential Provisioning Server
A team worker set as *Provisioned by its bundle* (team page, Workers tab) gets its templates and keys from the team's bundle instead of the server loading them before each production. Settings in `Options:Provisioning`:
 * `Server`: the server address (https); the worker pulls `api/WorkerProvisioning/Bundle` at start, every `IntervalSeconds` (default 300, 0 = never) and on `POST /provisioning/sync`; an unchanged bundle answers 304.
 * `Token` or `TokenFile` (`--provisioning-token-file`): the worker's provisioning token, shown once on the team page. Prefer a file (Docker secret) or an environment variable (`Options__Provisioning__Token`).
 * `BundleFile` (`--provisioning-bundle`): a bundle downloaded from the team page, read when there is no `Server` (offline worker).
 * `PublicKeys`: PEM public keys (or PEM file paths) of the server's `GET api/WorkerProvisioning/SigningKeys`; bundles must then be signed by one of them. Empty: signatures are not checked (warning at startup).
 * `ApplyMode`: `Immediate` (default; an encoding already started keeps the template it started with) or `WhenIdle` (waits until no encoding runs, at most `MaxIdleWaitSeconds`; `POST /provisioning/sync` then answers 503 with `Retry-After` while busy).

Keys of the bundle (database key values included) are kept in memory only. HSM keys are references (PKCS#11 key id) resolved by `PKCS11Library` with `PKCS11Password`, on the token labelled `PKCS11TokenLabel` (resolved to its slot at start), else on `PKCS11Slot`, else the first token. `GET /hsm` (API key) checks the HSM in a child process of the worker: token found, PIN accepted, number of secret keys seen; never the PIN. Templates and keys loaded another way (`TemplateRepository`, `KeyStore`, management API) are left alone; a bundle is never replaced by an older one. `GET /provisioning` gives the revision applied, the last sync and the last error.

# Use
By default, the server can be reached on http://localhost:5100/.
The REST API is documented with an embedded Swagger UI on http://localhost:5100/swagger/.

CORS allows requests from any origin by default when `Cors:Origins` is null or empty. To restrict origins, set `Cors:Origins` in appsettings to a list of origins, for example `"Cors": { "Origins": ["https://example.com"] }`. Origins must not include a trailing slash. Any method and headers are allowed; credentialed cross-origin requests (such as requests using cookies) are not supported. Restart the server after changing the CORS settings. CORS is not an authentication mechanism; configure an API key to protect the API.
