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

# Use
By default, the server can be reached on http://localhost:5100/.
The REST API is documented with an embedded Swagger UI on http://localhost:5100/swagger/.

CORS allows requests from any origin by default when `Cors:Origins` is null or empty. To restrict origins, set `Cors:Origins` in appsettings to a list of origins, for example `"Cors": { "Origins": ["https://example.com"] }`. Origins must not include a trailing slash. Any method and headers are allowed; credentialed cross-origin requests (such as requests using cookies) are not supported. Restart the server after changing the CORS settings. CORS is not an authentication mechanism; configure an API key to protect the API.
