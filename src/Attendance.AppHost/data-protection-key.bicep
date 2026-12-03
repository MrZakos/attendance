@description('The location Aspire passes to every template; the key has none of its own.')
param location string = resourceGroup().location

@description('The name of the Key Vault that holds the key.')
param keyVaultName string

resource vault 'Microsoft.KeyVault/vaults@2024-11-01' existing = {
  name: keyVaultName
}

resource dataProtectionKey 'Microsoft.KeyVault/vaults/keys@2024-11-01' = {
  parent: vault
  name: 'data-protection'
  properties: {
    kty: 'RSA'
    keySize: 3072
    keyOps: [
      'wrapKey'
      'unwrapKey'
    ]
  }
}

output keyId string = dataProtectionKey.properties.keyUri
