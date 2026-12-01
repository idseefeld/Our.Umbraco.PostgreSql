# docker-overlay: run an Umbraco 18.2.0 site image on PostgreSQL

This folder turns an existing Docker image of a published Umbraco **18.2.0** site into one that runs on PostgreSQL. The image keeps everything it has: site, views, settings, user, entrypoint. The overlay adds one layer of about 18 MB.

`overlay\build-info.json` records the Umbraco version the overlay is for and the branches and commits it was built from.

| Path | What it is |
|---|---|
| `Dockerfile` | Builds the PostgreSQL image from the site's image. |
| `overlay\bin\` | The Umbraco DLLs of the PostgreSQL build (18.2.0, assembly version 18.2.0.0 as in the NuGet packages), the provider and Npgsql, with `.pdb` files. |
| `overlay\deps.additions.json` | The `deps.json` entries for Npgsql and the provider. |
| `overlay\build-info.json` | `umbracoVersion`: the Umbraco version the overlay is for (`18.2.0`); the build refuses sites on other versions. Also the date, branches, commits and full versions of the build. |
| `overlay\Apply-Overlay.ps1` | Runs during `docker build`; works out which files change. A copy of `Apply-Overlay.ps1`. |
| `Apply-Overlay.ps1` | The source of that script. Edit this one: `build.ps1` copies it into `overlay\`. |
| `build.ps1` | Deletes `overlay\` and rebuilds it from the two repositories. Not needed to build the image. |

## What changes in the image

The PostgreSQL work changes Umbraco's code, not its dependencies. A publish of the PostgreSQL build has the same third-party DLLs as a stock 18.2.0 site, byte for byte, and the same backoffice client. So the overlay:

- **replaces** the site's `Umbraco.*.dll` files with the PostgreSQL build (17 for a site from the Umbraco template);
- **adds** `Npgsql.dll`, `Npgsql.EntityFrameworkCore.PostgreSQL.dll`, `Our.Umbraco.PostgreSql.dll` and `Our.Umbraco.PostgreSql.EFCore.dll`;
- **registers** those four in `<site>.deps.json`, since .NET loads only the assemblies that file lists.

It doesn't add the provider's package manifest (`App_Plugins/Our.Umbraco.PostgreSql/umbraco-package.json`). It defines no backoffice extensions; it would only list the provider under *Packages → Installed* in the backoffice.

It doesn't add Umbraco DLLs the site doesn't have, for example `Umbraco.Cms.DevelopmentMode.Backoffice.dll` when the site doesn't reference that package. Umbraco would find it at start, fail to load it, and stop.

## How it works

The `Dockerfile` has three stages:

1. `site`: the site's image.
2. `apply`: the .NET SDK image (for PowerShell). It copies the site folder out of the site's image and runs `Apply-Overlay.ps1` on that copy. The script writes only the changed files to `/out`, laid out like the site folder.
3. Final: the site's image again, plus `COPY /out/ → SITE_DIR`.

Nothing runs inside the final image (no `RUN`). Its user, entrypoint, environment variables and ports stay as they are.

`Apply-Overlay.ps1` stops the build if:
- the site isn't on Umbraco 18.2.0 (read from `Umbraco.Cms.Core` in `deps.json`);
- the folder doesn't hold exactly one `*.deps.json`;
- the site already references another version of Npgsql.

## Requirements

- An image of a **published** Umbraco 18.2.0 site: `<site>.dll`, `<site>.deps.json` and `wwwroot/` in one folder. That's what the Umbraco template's Dockerfile (`dotnet new umbraco --add-docker`) produces, in `/app`.
- The site uses `Umbraco.Cms` 18.2.0, optionally with `Umbraco.Cms.DevelopmentMode.Backoffice` 18.2.0. Other packages in the site keep their DLLs. Umbraco Forms, License and Commerce don't work on PostgreSQL.
- A machine with Docker that can pull `mcr.microsoft.com/dotnet/sdk:10.0`. Only the build needs it; the result doesn't contain it.
- PostgreSQL 18 or later, with the site's data copied over by the migration tool (`umbraco-pg-migrate`, see `..\test\test-docker`).

## Build

From this folder:

```sh
docker build --build-arg BASE_IMAGE=mysite:18.2 -t mysite:18.2-postgres .
```

If the site isn't in `/app`, add `--build-arg SITE_DIR=/path/to/site`.

The build log shows what changed:

```
Site: MySite.deps.json, Umbraco 18.2.0.
Replaced 17 DLLs: Umbraco.Cms.Api.Common.dll, ...
Added 4 DLLs: Npgsql.dll, Npgsql.EntityFrameworkCore.PostgreSQL.dll, Our.Umbraco.PostgreSql.dll, Our.Umbraco.PostgreSql.EFCore.dll
Registered 4 libraries in MySite.deps.json.
```

Docker shows only the last lines of a step. To see these lines, add `--progress=plain`.

To move the image into a closed cluster: `docker save mysite:18.2-postgres | gzip > mysite-postgres.tar.gz`, then `docker load -i` there, or push it to the cluster's registry.

## Alternative: in the site's own Dockerfile

Instead of a second image, the site's own Dockerfile can apply the overlay. Without `-OutPath`, `Apply-Overlay.ps1` updates the site folder in place.

Put the two lines in the **build stage, right after `dotnet publish`**, and point `-SitePath` at the publish output:
- That stage uses the .NET SDK image, which has PowerShell. The `aspnet` runtime image of the final stage doesn't have it.
- The final stage then copies the patched output wherever the site lives (`/opt/www`, `/app`, …) and needs no change.
- `/overlay` stays in the build stage and doesn't end up in the final image.

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# ... restore and build as before ...
RUN dotnet publish "MySite.csproj" -c Release -o /app/publish /p:UseAppHost=false
COPY --from=pgoverlay . /overlay/
RUN pwsh -NoProfile -NonInteractive -File /overlay/Apply-Overlay.ps1 -SitePath /app/publish -OverlayPath /overlay

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
COPY --from=build /app/publish /opt/www
# ... as before ...
```

`pgoverlay` is a named build context, so the overlay folder can stay outside the site's repository:

```sh
docker build --build-context pgoverlay=/path/to/docker-overlay/overlay -t mysite:18.2-postgres .
```

Alternatively, copy `overlay\` into the site's build context and use `COPY path/to/overlay/ /overlay/`.

The checks are the same as in the separate Dockerfile: the build stops if the site isn't on the overlay's Umbraco version. Running the script twice changes nothing the second time.

## Run

Start the new image exactly like the old one, and point it at PostgreSQL with two environment variables:

```
ConnectionStrings__umbracoDbDSN=Host=pg-host;Port=5432;Database=mysite;Username=umbraco;Password=...
ConnectionStrings__umbracoDbDSN_ProviderName=Npgsql
```

Environment variables override `appsettings.json`, so the image needs no settings changes. The image still runs on SQL Server with the old connection string, which is a useful check before migrating.

Notes:
- **Media**: they stay where the site keeps them: a volume on `/app/wwwroot/media` or blob storage. Mount the same volume.
- **Search indexes**: Umbraco rebuilds them on the first start.
- **`Error: libgssapi_krb5.so.2: cannot open shared object file`** at start: Npgsql looks for Kerberos support, which the .NET base image doesn't have. It's harmless. To silence it, add `;GSS Encryption Mode=Disable` to the connection string.
- **Login over plain HTTP**: the backoffice login refuses `http://` (`This server only accepts HTTPS requests`), as on any 18.2 site. For a test without TLS, set `Umbraco__CMS__Global__UseHttps=false`.

## Tested

On 2026-10-12 with an image built by the Umbraco 18.2.0 template's own Dockerfile (`dotnet new umbraco --add-docker`, plus the starter kit), on a PostgreSQL copy of a starter-kit database made by the migration tool:

- the build replaced 17 DLLs and added 4;
- the site started; all 19 pages, media and CSS returned 200;
- backoffice login worked, the content tree and editor opened, and *Save and publish* wrote a new version to PostgreSQL;
- the Umbraco log had 0 errors.

`Apply-Overlay.ps1` was also run:
- on a site without `Umbraco.Cms.DevelopmentMode.Backoffice`: it left that DLL out;
- on a site whose `deps.json` claims 18.2.1: it refused.

## Rebuilding `overlay\`

Needs PowerShell 7. Check out `dev/postgres-18.2` in the Umbraco repository first, then pass both repositories:

```powershell
.\build.ps1 -UmbracoRoot D:\d\Umbraco -ProviderRoot 'D:\d\Umbraco PostgreSQL' -ReferencePath <a stock 18.2.0 site, published>
```

It publishes `Umbraco.Site` from `-ProviderRoot` in Release, which compiles Umbraco from the `-UmbracoRoot` checkout, and refills `overlay\`.

With `-ReferencePath`, it also checks that every other DLL of that publish equals the stock site's. The overlay doesn't ship those DLLs, so a difference would mean it's missing something.
