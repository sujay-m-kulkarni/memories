// Everything Memories needs in Azure, in one resource group. Deployed by .github/workflows/deploy-backend.yml
// on every merge to main that touches backend/ or infra/. See docs/guides/azure-setup.md.
//
//   Storage account   photos: one private container per user, made by the API; no account keys (Entra only)
//   Azure SQL         users, phones, photo details; free offer (serverless, pauses when idle)
//   Container Apps    the API; scales to zero; its managed identity reaches storage and SQL, no passwords
//   Log Analytics     API logs, with a small daily cap
//   Budget            email when the month's cost passes 80% of the budget
//
// The resource group (rg-memories-prod-cin-001) is made once by docs/guides/azure-setup.md and holds only Memories.

targetScope = 'resourceGroup'

@description('Azure region. Central India by default.')
param location string = resourceGroup().location

// Names follow Microsoft's Cloud Adoption Framework convention:
//   <resource type abbreviation>-<workload>-<environment>-<region>-<instance>
// e.g. ca-memories-api-prod-cin-001. Storage accounts allow only lower-case letters and digits (no hyphens).
// Storage and SQL server names must be unique across all of Azure, so they end in 4 characters derived from
// this resource group instead of 001.

@description('Workload name used in every resource name.')
@minLength(3)
@maxLength(10)
param workload string = 'memories'

@description('Environment: prod, dev or test.')
@allowed([ 'prod', 'dev', 'test' ])
param environmentName string = 'prod'

@description('Short region code used in names (cin = Central India).')
param regionCode string = 'cin'

@description('Instance number in names.')
param instance string = '001'

@description('Who owns these resources, for the owner tag.')
param owner string = 'Sujay Kulkarni'

@description('API container image, e.g. ghcr.io/sujay-m-kulkarni/memories-api:<commit>.')
param image string

@description('Admin key for /admin routes (32+ characters). Kept as a Container Apps secret.')
@secure()
@minLength(32)
param adminKey string

@description('Google web client id(s) that sign-in tokens must be issued for.')
param googleClientIds array = [
  '551245203299-je1rdd4mvqcs16td3kaganpjvkhf5omf.apps.googleusercontent.com'
]

@description('Monthly budget in the subscription\'s billing currency (₹ for an Indian subscription).')
param monthlyBudget int = 600

@description('Who gets the budget email.')
param budgetEmail string

@description('First day of the budget period. Leave the default.')
param budgetStart string = utcNow('yyyy-MM-01')

var unique4 = take(uniqueString(resourceGroup().id), 4)
var name = {
  storage: take('st${workload}${environmentName}${regionCode}${unique4}', 24)
  sqlServer: 'sql-${workload}-${environmentName}-${regionCode}-${unique4}'
  sqlDb: 'sqldb-${workload}-${environmentName}'
  logs: 'log-${workload}-${environmentName}-${regionCode}-${instance}'
  environment: 'cae-${workload}-${environmentName}-${regionCode}-${instance}'
  api: 'ca-${workload}-api-${environmentName}-${regionCode}-${instance}'
  budget: 'budget-${workload}-${environmentName}-monthly'
}

// Tags on every resource, for cost reports and to see at a glance what something is for.
var tags = {
  workload: workload
  environment: environmentName
  owner: owner
  managedBy: 'bicep'
  repo: 'sujay-m-kulkarni/memories'
}

// ---------------------------------------------------------------- Storage

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: name.storage
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' } // one region; keep a copy on an external drive at home
  properties: {
    accessTier: 'Hot' // previews; the app uploads originals straight into the Cold tier
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false // only Entra sign-in; links are user-delegation SAS
    defaultToOAuthAuthentication: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    isVersioningEnabled: true // an overwritten or bad edit can be undone
    deleteRetentionPolicy: { enabled: true, days: 30 } // deleted photos come back for 30 days
    containerDeleteRetentionPolicy: { enabled: true, days: 30 } // so does a removed user's container
  }
}

// Old versions cost money too: drop them after 30 days.
resource lifecycle 'Microsoft.Storage/storageAccounts/managementPolicies@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    policy: {
      rules: [
        {
          name: 'drop-old-versions'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: { blobTypes: [ 'blockBlob' ] }
            actions: {
              version: { delete: { daysAfterCreationGreaterThan: 30 } }
            }
          }
        }
      ]
    }
  }
  dependsOn: [ blobService ]
}

// ---------------------------------------------------------------- Logs

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: name.logs
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: json('0.1') } // a runaway log can't run up the bill
  }
}

// ---------------------------------------------------------------- API (Container Apps)

resource env 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: name.environment
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

var googleEnv = [for (id, i) in googleClientIds: { name: 'Google__ClientIds__${i}', value: id }]

var sqlHost = '${name.sqlServer}${environment().suffixes.sqlServerHostname}'
var sqlConnection = 'Server=tcp:${sqlHost},1433;Database=${name.sqlDb};Authentication=Active Directory Managed Identity;Encrypt=True;Connect Timeout=60;'

resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: name.api
  location: location
  tags: tags
  identity: { type: 'SystemAssigned' }
  properties: {
    managedEnvironmentId: env.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false // HTTPS only
      }
      secrets: [
        { name: 'admin-key', value: adminKey }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: image
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: concat([
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'Admin__Key', secretRef: 'admin-key' }
            { name: 'Database__Provider', value: 'SqlServer' }
            { name: 'ConnectionStrings__Memories', value: sqlConnection }
            { name: 'Storage__AccountUrl', value: storage.properties.primaryEndpoints.blob }
          ], googleEnv)
          probes: [
            {
              type: 'Liveness'
              httpGet: { path: '/health', port: 8080 }
              initialDelaySeconds: 10
              periodSeconds: 60
            }
          ]
        }
      ]
      scale: {
        minReplicas: 0 // costs nothing while nobody uses it; first request after a while takes a few seconds
        maxReplicas: 1
        rules: [
          { name: 'http', http: { metadata: { concurrentRequests: '20' } } }
        ]
      }
    }
  }
}

// The API reads and writes photos and signs upload/download links (user delegation keys).
var storageBlobDataContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
resource apiCanUseStorage 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, api.id, storageBlobDataContributor)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributor)
    principalId: api.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------- Database (Azure SQL free offer)

// Entra-only sign-in; the API's own identity is the database admin, so there is no SQL password anywhere.
resource sql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: name.sqlServer
  location: location
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Application'
      login: name.api
      sid: api.identity.principalId
      tenantId: subscription().tenantId
      azureADOnlyAuthentication: true
    }
  }
}

// Lets Azure services (the API) through the firewall. Sign-in is still Entra-only.
resource sqlAllowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource db 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sql
  name: name.sqlDb
  location: location
  tags: tags
  sku: { name: 'GP_S_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 2 }
  properties: {
    useFreeLimit: true // 100,000 vCore seconds and 32 GB free every month
    freeLimitExhaustionBehavior: 'AutoPause' // never bills: pauses until next month instead
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368 // 32 GB
  }
}

// ---------------------------------------------------------------- Budget

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = {
  name: name.budget
  properties: {
    category: 'Cost'
    amount: monthlyBudget
    timeGrain: 'Monthly'
    timePeriod: { startDate: budgetStart }
    notifications: {
      over80: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: [ budgetEmail ]
      }
      forecastOver100: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [ budgetEmail ]
      }
    }
  }
}

output apiUrl string = 'https://${api.properties.configuration.ingress.fqdn}'
output storageAccount string = storage.name
output sqlServer string = sqlHost
