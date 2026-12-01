# Azure setup (one time)

Everything in Azure is described in [`infra/main.bicep`](../../infra/main.bicep) and deployed by
[`.github/workflows/deploy-backend.yml`](../../.github/workflows/deploy-backend.yml) on every merge to `main` that
touches `backend/` or `infra/`. Nobody creates resources by hand. This page is the one-time part: a resource group,
a sign-in for GitHub, and a few repository settings. **All of it works from a phone browser.**

## Names

Everything follows Microsoft's Cloud Adoption Framework naming: `<type>-<workload>-<environment>-<region>-<instance>`,
with `cin` for Central India. Memories has **its own resource group** with nothing else in it, so its cost and
access are separate from any other project (such as VERA). Storage and SQL server names must be unique across all of
Azure, so they end in four characters made from the resource group instead of `001`. Every resource is tagged
`workload=memories`, `environment=prod`, `owner`, `managedBy=bicep` and `repo`.

## What gets created (resource group `rg-memories-prod-cin-001`, Central India)

| Resource | What it's for | Expected cost |
|---|---|---|
| Storage account `stmemoriesprodcin` + 4 | Photos: one private container per user (`u-<user id>`); 30-day soft delete; versioning | About ₹480/month for 1 TB (originals in Cold) |
| SQL server `sql-memories-prod-cin-` + 4, database `sqldb-memories-prod` | Users, phones, photo details. Free offer: pauses instead of billing | ₹0 |
| Container Apps environment `cae-memories-prod-cin-001`, app `ca-memories-api-prod-cin-001` | The API. Scales to zero when idle | ₹0 within the monthly free grant |
| Log Analytics `log-memories-prod-cin-001` | API logs, capped at 0.1 GB a day, kept 30 days | A few rupees |
| Budget `budget-memories-prod-monthly` | Email at 80% of ₹600, and if the month is forecast to go over | ₹0 |

No passwords or storage keys exist: the API signs in to storage and SQL with its own managed identity, and GitHub
signs in to Azure with a short-lived token (OIDC).

## Step 1 — Open Azure Cloud Shell

1. Open **portal.azure.com** in Chrome on the phone (⋮ › **Desktop site** helps) and sign in with the account that
   owns your **personal** subscription (not a client's or employer's).
2. Tap the **Cloud Shell** icon (`>_`) at the top, choose **Bash**. If asked about storage, choose
   **No storage account required** and pick your subscription.
3. Check the subscription: `az account show --query name -o tsv`. If it's the wrong one:
   `az account set --subscription "<name>"`.

## Step 2 — Create the resource group and the GitHub sign-in

Paste this whole block into Cloud Shell (long-press › Paste). It prints three values at the end.

```bash
RG=rg-memories-prod-cin-001
REPO=sujay-m-kulkarni/memories
az group create -n $RG -l centralindia --tags workload=memories environment=prod owner="Sujay Kulkarni" -o none
for p in Microsoft.App Microsoft.OperationalInsights Microsoft.Sql Microsoft.Storage Microsoft.Consumption; do
  az provider register -n $p -o none
done
APP=$(az ad app create --display-name sp-memories-github-prod --query appId -o tsv)
az ad sp create --id $APP -o none
az ad app federated-credential create --id $APP --parameters "{\"name\":\"github-main\",\"issuer\":\"https://token.actions.githubusercontent.com\",\"subject\":\"repo:$REPO:ref:refs/heads/main\",\"audiences\":[\"api://AzureADTokenExchange\"]}" -o none
sleep 30   # let the new identity reach every Azure region
az role assignment create --assignee $APP --role Owner --scope $(az group show -n $RG --query id -o tsv) -o none
echo "AZURE_CLIENT_ID=$APP"
echo "AZURE_TENANT_ID=$(az account show --query tenantId -o tsv)"
echo "AZURE_SUBSCRIPTION_ID=$(az account show --query id -o tsv)"
```

*Why Owner on the resource group only:* the deployment gives the API access to storage, which needs permission to
assign roles. It can't touch anything outside `rg-memories-prod-cin-001`.

## Step 3 — Make an admin key

Still in Cloud Shell:

```bash
openssl rand -base64 36
```

Copy the result: that is `MEM_ADMIN_KEY`. Save it in your password manager too; you need it to approve Gmail
addresses (step 6).

## Step 4 — Add the settings to GitHub

On github.com/sujay-m-kulkarni/memories › **Settings** › **Secrets and variables** › **Actions**:

**Secrets** tab › **New repository secret**, four times:

| Name | Value |
|---|---|
| `AZURE_CLIENT_ID` | from step 2 |
| `AZURE_TENANT_ID` | from step 2 |
| `AZURE_SUBSCRIPTION_ID` | from step 2 |
| `MEM_ADMIN_KEY` | from step 3 |

**Variables** tab › **New repository variable**:

| Name | Value |
|---|---|
| `MEM_BUDGET_EMAIL` | the email for budget alerts |

## Step 5 — First deploy, and make the API image public

1. Merge the PR (or **Actions** › **Deploy backend** › **Run workflow** on `main`).
2. The first run pushes the API image, then deploys. Azure can't pull a **private** image, so the first health
   check fails. That's expected.
3. On GitHub: your profile › **Packages** › **memories-api** › **Package settings** › **Change visibility** ›
   **Public**. (The image holds only the compiled API: no keys, settings or photos.)
4. **Actions** › the failed **Deploy backend** run › **Re-run jobs**. It ends with "API is up" and the API's address
   in the run summary.

From then on, every merge deploys by itself.

## Step 6 — Approve Gmail addresses

In Cloud Shell, with the API address from the run summary and your admin key:

```bash
API=https://ca-memories-api-prod-cin-001.<…>.centralindia.azurecontainerapps.io
KEY='<MEM_ADMIN_KEY>'
curl -s -X POST $API/admin/allowed-emails -H "X-Admin-Key: $KEY" -H "Content-Type: application/json" \
  -d '{"email":"you@gmail.com","displayName":"Sujay"}'
curl -s $API/admin/allowed-emails -H "X-Admin-Key: $KEY"
```

Add the same address as a **test user** in Google Cloud (Google Auth Platform › Audience) while the Google app is
in testing mode. Each approved person gets their own container the first time they sign in on a phone.

## If something goes wrong

| Symptom | Fix |
|---|---|
| Deploy says `AuthorizationFailed` for a role assignment | Step 2's `az role assignment create` didn't run; run that line again |
| `MissingSubscriptionRegistration` | A provider wasn't registered yet; wait a few minutes and re-run the job |
| Health check fails, log says image can't be pulled | Step 5.3: make the package public, re-run |
| Budget step fails with "not supported" | Some subscription types (free trial, sponsorship) don't allow budgets; set one in the portal under Cost Management instead and remove the budget block |
| API slow on the first request after a while | Normal: the API scales to zero and the database pauses; it wakes in a few seconds to a minute |
