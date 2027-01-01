resource "aws_db_subnet_group" "demo" {
  name       = local.name
  subnet_ids = aws_subnet.database[*].id
}

resource "aws_db_instance" "demo" {
  identifier     = local.name
  engine         = "postgres"
  engine_version = "17"
  instance_class = "db.t4g.micro"
  db_name        = "opspilot"

  allocated_storage = 20
  storage_type      = "gp3"
  storage_encrypted = true

  db_subnet_group_name   = aws_db_subnet_group.demo.name
  vpc_security_group_ids = [aws_security_group.groups["database"].id]
  publicly_accessible    = false
  ca_cert_identifier     = "rds-ca-rsa2048-g1"

  # AWS creates and keeps this password. Only the task that creates the roles reads it.
  username                    = "administrator"
  manage_master_user_password = true

  auto_minor_version_upgrade = true
  backup_retention_period    = 1

  # The demo holds recordings that every deployment writes again, and it must be possible to remove it.
  skip_final_snapshot      = true
  delete_automated_backups = true
  deletion_protection      = false
}

# These values are never written to the state or to a plan. AWS gets them when the version below changes.
ephemeral "random_password" "role" {
  for_each = local.roles
  length   = 48
  special  = false
}

ephemeral "random_password" "encryption" {
  length  = 64
  special = false
}

locals {
  secrets_version = 1
  roles           = { owner = "opspilot", application = "opspilot_app" }
}

# The password and the connection string are one secret, so that an interrupted run cannot leave two different passwords.
resource "aws_secretsmanager_secret" "role" {
  for_each                = local.roles
  name                    = "${local.name}/database-${each.key}"
  recovery_window_in_days = 0
}

resource "aws_secretsmanager_secret_version" "role" {
  for_each                 = local.roles
  secret_id                = aws_secretsmanager_secret.role[each.key].id
  secret_string_wo_version = local.secrets_version

  secret_string_wo = jsonencode({
    password = ephemeral.random_password.role[each.key].result
    connection = join(";", [
      "Host=${aws_db_instance.demo.address}", "Port=5432", "Database=opspilot", "Username=${each.value}",
      "Password=${ephemeral.random_password.role[each.key].result}",
      "SSL Mode=VerifyFull", "Root Certificate=/etc/ssl/rds.pem", "Maximum Pool Size=20",
    ])
  })
}

resource "aws_secretsmanager_secret" "encryption" {
  name                    = "${local.name}/credential-encryption-key"
  recovery_window_in_days = 0
}

resource "aws_secretsmanager_secret_version" "encryption" {
  secret_id                = aws_secretsmanager_secret.encryption.id
  secret_string_wo_version = local.secrets_version
  secret_string_wo         = base64sha256(ephemeral.random_password.encryption.result)
}
