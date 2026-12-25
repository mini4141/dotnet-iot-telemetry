resource "azurerm_eventhub_namespace" "stream" {
  name                = "evhns-iot-${random_string.suffix.result}"
  resource_group_name = azurerm_resource_group.rg.name
  location            = var.location
  sku                 = "Standard" # Basic has no Kafka endpoint
  capacity            = 1
  tags                = local.tags
}

resource "azurerm_eventhub" "telemetry" {
  name              = "telemetry"
  namespace_id      = azurerm_eventhub_namespace.stream.id
  partition_count   = 3
  message_retention = 1
}

resource "azurerm_eventhub_namespace_authorization_rule" "services" {
  name                = "services"
  namespace_name      = azurerm_eventhub_namespace.stream.name
  resource_group_name = azurerm_resource_group.rg.name
  listen              = true
  send                = true
  manage              = false
}

resource "azurerm_postgresql_flexible_server" "pg" {
  name                          = "psql-iot-${random_string.suffix.result}"
  resource_group_name           = azurerm_resource_group.rg.name
  location                      = var.location
  version                       = "16"
  sku_name                      = "GP_Standard_D2ds_v4" # B1ms is refused for this subscription in the region
  storage_mb                    = 32768
  backup_retention_days         = 7
  geo_redundant_backup_enabled  = false
  public_network_access_enabled = false
  delegated_subnet_id           = azurerm_subnet.postgres.id
  private_dns_zone_id           = azurerm_private_dns_zone.postgres.id
  administrator_login           = "telemetry"
  administrator_password        = local.env["POSTGRES_PASSWORD"]
  tags                          = local.tags
  lifecycle { ignore_changes = [zone] }
  depends_on = [azurerm_private_dns_zone_virtual_network_link.postgres]
}

resource "azurerm_postgresql_flexible_server_database" "telemetry" {
  name      = "telemetry"
  server_id = azurerm_postgresql_flexible_server.pg.id
  charset   = "UTF8"
  collation = "en_US.utf8"
}

resource "azurerm_key_vault" "kv" {
  name                       = "kv-iot-${random_string.suffix.result}"
  resource_group_name        = azurerm_resource_group.rg.name
  location                   = var.location
  tenant_id                  = data.azurerm_client_config.me.tenant_id
  sku_name                   = "standard"
  soft_delete_retention_days = 7
  purge_protection_enabled   = false
  tags                       = local.tags

  access_policy { # the deployer writes the secrets
    tenant_id          = data.azurerm_client_config.me.tenant_id
    object_id          = data.azurerm_client_config.me.object_id
    secret_permissions = ["Get", "List", "Set", "Delete", "Purge", "Recover"]
  }
  access_policy { # the CSI driver in the cluster reads them
    tenant_id          = data.azurerm_client_config.me.tenant_id
    object_id          = azurerm_kubernetes_cluster.aks.key_vault_secrets_provider[0].secret_identity[0].object_id
    secret_permissions = ["Get"]
  }
}

resource "azurerm_key_vault_secret" "platform" {
  for_each     = toset(concat(nonsensitive(keys(local.env)), ["EVENTHUBS_CONNECTION"]))
  name         = lower(replace(each.key, "_", "-"))
  value        = local.secrets[each.key]
  key_vault_id = azurerm_key_vault.kv.id
  tags         = local.tags
}
