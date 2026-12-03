# Deployment

The backend runs as one container on Azure Container Apps (consumption plan, scaled to zero when idle), on a PostgreSQL database and an S3-compatible bucket of Supabase. The frontend is a separate Azure Static Web App and reaches this backend across origins. The image is built by the .NET SDK (no Dockerfile) and kept in the GitHub Container Registry.

## What the host reads

Every value is an environment variable of the container app; the ones marked secret are stored as secrets of the container app and referenced with `secretref:`.

| Variable | Secret | Value |
|---|---|---|
| `ConnectionStrings__Database` | yes | The Supabase **session pooler** connection string (port 5432, user `postgres.<project ref>`), with `SSL Mode=Require`. The direct connection is IPv6 only. |
| `Jwt__SigningKey` | yes | A random key of at least 32 characters. The value in `appsettings.json` is for development only. |
| `Identity__BootstrapAdmin__Username`, `Identity__BootstrapAdmin__Password` | password | The first administrator, created only while the users table is empty. |
| `Operations__Attachments__Store` | no | `S3` |
| `Operations__Attachments__S3__Endpoint` | no | `https://<project ref>.storage.supabase.co/storage/v1/s3` |
| `Operations__Attachments__S3__Region` | no | The region shown beside the endpoint in the Supabase storage settings. |
| `Operations__Attachments__S3__Bucket` | no | The bucket, created by hand as a private bucket. |
| `Operations__Attachments__S3__AccessKey`, `Operations__Attachments__S3__SecretKey` | yes | An S3 access key pair generated in the Supabase storage settings. |
| `Cors__AllowedOrigins__0` | no | The address of the frontend, without a trailing slash. A second origin (a custom domain) goes in `Cors__AllowedOrigins__1`. |

## First setup

Done once, by hand. The region is the one of the Supabase project (North Europe beside `eu-west-1`); the image of the first command is a placeholder that listens on the same port, replaced by the first deploy.

1. Supabase: create the project, a private bucket, and an S3 access key pair.
2. Azure:

   ```bash
   az group create --name priamus-trips --location northeurope
   az containerapp env create --name priamus-trips --resource-group priamus-trips --location northeurope
   az containerapp create --name priamus-trips-api --resource-group priamus-trips --environment priamus-trips \
     --image mcr.microsoft.com/dotnet/samples:aspnetapp --ingress external --target-port 8080 \
     --min-replicas 0 --max-replicas 1 --cpu 0.25 --memory 0.5Gi
   az containerapp secret set --name priamus-trips-api --resource-group priamus-trips --secrets \
     database="<connection string>" jwt-key="<key>" admin-password="<password>" s3-access="<key id>" s3-secret="<secret>"
   az containerapp update --name priamus-trips-api --resource-group priamus-trips --set-env-vars \
     ConnectionStrings__Database=secretref:database Jwt__SigningKey=secretref:jwt-key \
     Identity__BootstrapAdmin__Username=admin Identity__BootstrapAdmin__Password=secretref:admin-password \
     Operations__Attachments__Store=S3 Operations__Attachments__S3__Endpoint="<endpoint>" \
     Operations__Attachments__S3__Region="<region>" Operations__Attachments__S3__Bucket="<bucket>" \
     Operations__Attachments__S3__AccessKey=secretref:s3-access Operations__Attachments__S3__SecretKey=secretref:s3-secret \
     Cors__AllowedOrigins__0="<frontend address>"
   ```

   One replica at most: the upload rate limit is counted in the memory of the host.
3. GitHub, for the `deploy` job of `.github/workflows/ci.yml`:
   - secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` (an app registration with a federated credential for this repository and the Contributor role on the resource group). The subject of the credential must be exactly the one GitHub presents, which carries the numeric ids of the owner and of the repository (`repo:<owner>@<id>/<repository>@<id>:ref:refs/heads/master`): the `azure/login` step prints it as "subject claim";
   - variables `AZURE_CONTAINER_APP`, `AZURE_RESOURCE_GROUP`.
4. After the first run of the job, make the package `ghcr.io/<owner>/<repository>` public in its GitHub settings, or give the container app a registry credential: the container app must be able to pull it.

## Migrations

No pipeline migrates the database, and the host does not migrate at startup outside Development: a migration started by mistake on the production database cannot be taken back. Migrations are applied by hand, by the person who deploys, before a deploy that carries new ones (and once before the very first deploy, on the empty database).

The host started with `--migrate` applies the pending migrations of every module and exits without serving. From a checkout of the commit being deployed:

```bash
ConnectionStrings__Database="<production connection string>"   dotnet run --project src/Priamus.Trips.Host -c Release --no-launch-profile -- --migrate
```

The connection string is typed for that one command and stored nowhere in the repository or in GitHub. A migration must leave the schema usable by the image still running, because it is applied before the new image serves. A deploy made without its migrations leaves the new image on the old schema: its requests fail until the migrations are applied.

## Each deploy

1. If the commit carries new migrations, apply them as above.
2. Run the `CI` workflow by hand on `master` (Actions tab, "Run workflow"), once the run started by the push of that commit has passed. The deploy does not run the tests again: it stops if that run is missing, still running or failed. Otherwise it publishes the image and points the container app at it.
