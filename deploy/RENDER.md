# Deploy ATAD to Render

ATAD can run on Render as a Docker web service. The included `Dockerfile` publishes the .NET 10 app and listens on `0.0.0.0:10000`; `render.yaml` defines the service, health check, environment settings, and a persistent disk for application data.

## Before you deploy

- Push this repository to GitHub. Keep the repository private if it contains project work you do not want public.
- Create a Render account and connect it to GitHub.
- This Blueprint uses the **Starter** plan because Render persistent disks are not available on the Free web-service plan. SQLite requires a persistent disk to keep data across deploys. Run a single service instance when using SQLite.
- Choose an initial administrator password that meets ATAD's policy: at least 12 characters with uppercase and lowercase letters, a digit, a symbol, and at least 6 unique characters. Store it in a password manager.

## Create the Render service

1. In the Render Dashboard, choose **New → Blueprint** and select the GitHub repository containing ATAD.
2. Render reads `render.yaml`. Confirm the `atad-net` service name and region, and provide a value for the secret `ATAD_Seed__AdminPassword` when prompted. Do not put the password in Git or in `render.yaml`.
3. Create and deploy the Blueprint. It configures a 1 GB persistent disk mounted at `/var/data`, sets SQLite to use that directory, enables HTTPS, and keeps demo data disabled.
4. Open **Logs** for the service and wait for the deployment to become live. The app applies database migrations and creates the initial administrator on first startup.
5. Visit `https://atad-net.onrender.com/health`. A healthy service returns `{"status":"Healthy"}`. Then visit the service root and sign in as `admin` with the initial password. ATAD requires the administrator to change that password at first sign-in.
6. After confirming access, replace or remove the initial `ATAD_Seed__AdminPassword` secret. The initialized administrator account is not reset on later deploys.

## Host name and custom domains

The Blueprint sets `ATAD_AllowedHosts` to `atad-net.onrender.com`. If Render assigns a different service hostname, update this environment variable to that exact hostname in the service's **Environment** settings. For a custom domain, add its hostname to `ATAD_AllowedHosts` as well, separated by a semicolon, then redeploy.

## Data and operations

The persistent disk stores the SQLite database, attachments, logs, backups, and ASP.NET data-protection keys under `/var/data`. Do not remove the disk or change its mount path unless you have backed up and migrated this data. Configure and test backups before storing any important information. SQLite is intended for a single web-service instance; do not scale this configuration horizontally.

The app trusts `X-Forwarded-Proto` in Render mode so HTTPS redirection and secure cookies work behind Render's TLS-terminating proxy. `X-Forwarded-For` is deliberately not trusted in this mode, so request rate limiting uses the proxy address. `ATAD_Security__TrustForwardedHeaders=true` is only safe behind a managed proxy that overwrites the forwarded scheme header; do not expose this setting for direct, unproxied deployments. Deployments with fixed proxy IPs should instead configure `ATAD_Security__TrustedProxies__0` and leave `TrustForwardedHeaders` false.

## Troubleshooting

- **Host rejected / HTTP 400:** Check `ATAD_AllowedHosts` against the exact hostname in the browser.
- **HTTPS redirect loop:** Confirm `ATAD_Security__RequireHttps=true`, `ATAD_Security__TrustForwardedHeaders=true`, and that the service is deployed behind Render's HTTPS proxy.
- **Database or file access errors:** Confirm the disk is mounted at `/var/data` and `ATAD_Storage__DataDirectory=/var/data`.
- **Health check fails:** Inspect the service logs for startup, migration, or database errors before redeploying.
- **Database resets after deployment:** Confirm the service has an attached persistent disk and all data paths remain under `/var/data`.

See the [Render web-service guide](https://render.com/docs/web-services) and [persistent disk guide](https://render.com/docs/disks) for current platform details.
