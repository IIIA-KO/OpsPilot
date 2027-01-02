resource "aws_ecs_cluster" "demo" {
  name = local.name
}

resource "aws_cloudwatch_log_group" "demo" {
  name              = "/${local.name}"
  retention_in_days = 7
}

data "aws_iam_policy_document" "tasks" {
  statement {
    actions = ["sts:AssumeRole"]

    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }

    condition {
      test     = "StringEquals"
      variable = "aws:SourceAccount"
      values   = [local.account]
    }
  }
}

locals {
  # Which secrets the start of a task may read. The programs themselves have no access to AWS.
  readable = {
    runtime = [aws_secretsmanager_secret.role["application"].arn, aws_secretsmanager_secret.encryption.arn]
    setup = [
      aws_secretsmanager_secret.role["application"].arn,
      aws_secretsmanager_secret.role["owner"].arn,
      aws_secretsmanager_secret.encryption.arn,
      aws_db_instance.demo.master_user_secret[0].secret_arn,
    ]
  }
}

resource "aws_iam_role" "task" {
  for_each             = local.readable
  name                 = "${local.name}-task-${each.key}"
  assume_role_policy   = data.aws_iam_policy_document.tasks.json
  permissions_boundary = "arn:aws:iam::${local.account}:policy/${local.name}-boundary"
}

data "aws_iam_policy_document" "task" {
  for_each = local.readable

  statement {
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    actions   = ["ecr:BatchCheckLayerAvailability", "ecr:BatchGetImage", "ecr:GetDownloadUrlForLayer"]
    resources = ["arn:aws:ecr:eu-north-1:${local.account}:repository/${local.name}/*"]
  }

  statement {
    actions   = ["logs:CreateLogStream", "logs:PutLogEvents"]
    resources = ["${aws_cloudwatch_log_group.demo.arn}:*"]
  }

  statement {
    actions   = ["secretsmanager:GetSecretValue"]
    resources = each.value
  }
}

resource "aws_iam_role_policy" "task" {
  for_each = local.readable
  name     = "start"
  role     = aws_iam_role.task[each.key].name
  policy   = data.aws_iam_policy_document.task[each.key].json
}

locals {
  application = {
    Demo__Enabled = "true"
    Demo__Mode    = "Recorded"
    # The audit events of a public site hold addresses of visitors.
    Retention__AuditEventsDays = "7"
  }

  key_secret = {
    name      = "Security__CredentialEncryption__Key"
    valueFrom = aws_secretsmanager_secret.encryption.arn
  }

  connection = {
    for role in keys(local.roles) : role => {
      name      = "ConnectionStrings__DefaultConnection"
      valueFrom = "${aws_secretsmanager_secret.role[role].arn}:connection::"
    }
  }

  container = {
    for name in ["roles", "migrate", "prepare", "api", "worker"] : name => {
      name                   = name
      essential              = true
      readonlyRootFilesystem = true
      linuxParameters        = { capabilities = { drop = ["ALL"] }, initProcessEnabled = false }
      mountPoints            = [{ sourceVolume = "tmp", containerPath = "/tmp", readOnly = false }]
      logConfiguration = {
        logDriver = "awslogs"
        options = {
          awslogs-group         = aws_cloudwatch_log_group.demo.name
          awslogs-region        = "eu-north-1"
          awslogs-stream-prefix = name
        }
      }
    }
  }

  health_check = {
    command = ["CMD", "bash", "-c", join(" ", [
      "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 &&",
      "read -r status <&3 && [[ \"$status\" == *\" 200 \"* ]]",
    ])]
    interval    = 10
    timeout     = 3
    retries     = 3
    startPeriod = 20
  }

  # The workflow "Deploy the demo" replaces this tag in new revisions of the task definitions.
  tag = "none"

  tasks = {
    # In this order: create the roles, migrate, write the recordings. Each step starts only if the one before worked.
    setup = [
      merge(local.container["roles"], {
        image     = "${local.registry}/database:${local.tag}"
        essential = false
        environment = [
          { name = "POSTGRES_DB", value = "opspilot" },
          { name = "PGHOST", value = aws_db_instance.demo.address },
          { name = "PGSSLMODE", value = "verify-full" },
          { name = "PGSSLROOTCERT", value = "/etc/ssl/rds.pem" },
        ]
        secrets = [
          { name = "POSTGRES_USER", valueFrom = "${aws_db_instance.demo.master_user_secret[0].secret_arn}:username::" },
          { name = "PGPASSWORD", valueFrom = "${aws_db_instance.demo.master_user_secret[0].secret_arn}:password::" },
          { name = "POSTGRES_PASSWORD", valueFrom = "${aws_secretsmanager_secret.role["owner"].arn}:password::" },
          { name = "POSTGRES_APP_PASSWORD", valueFrom = "${aws_secretsmanager_secret.role["application"].arn}:password::" },
        ]
      }),
      merge(local.container["migrate"], {
        image     = "${local.registry}/worker:${local.tag}"
        command   = ["migrate"]
        essential = false
        secrets   = [local.connection["owner"]]
        dependsOn = [{ containerName = "roles", condition = "SUCCESS" }]
      }),
      merge(local.container["prepare"], {
        image       = "${local.registry}/worker:${local.tag}"
        command     = ["prepare-demo"]
        environment = [for name, value in local.application : { name = name, value = value }]
        secrets     = [local.connection["application"], local.key_secret]
        dependsOn   = [{ containerName = "migrate", condition = "SUCCESS" }]
      }),
    ]

    api = [merge(local.container["api"], {
      image        = "${local.registry}/api:${local.tag}"
      portMappings = [{ containerPort = 8080, protocol = "tcp" }]
      healthCheck  = local.health_check
      mountPoints = concat(local.container["api"].mountPoints, [
        # A new container has new keys, so a deployment signs the visitors out. They sign in with one click.
        { sourceVolume = "keys", containerPath = "/keys", readOnly = false },
      ])
      environment = [
        for name, value in merge(local.application, {
          DataProtection__KeysPath         = "/keys"
          ReverseProxy__ProtocolHeader     = "CloudFront-Forwarded-Proto"
          ReverseProxy__TrustedNetworks__0 = aws_subnet.balancer[0].cidr_block
          ReverseProxy__TrustedNetworks__1 = aws_subnet.balancer[1].cidr_block
        }) : { name = name, value = value }
      ]
      secrets = [local.connection["application"], local.key_secret]
    })]

    worker = [merge(local.container["worker"], {
      image       = "${local.registry}/worker:${local.tag}"
      healthCheck = local.health_check
      environment = [for name, value in local.application : { name = name, value = value }]
      secrets     = [local.connection["application"], local.key_secret]
    })]
  }
}

resource "aws_ecs_task_definition" "demo" {
  for_each                 = local.tasks
  family                   = "${local.name}-${each.key}"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = aws_iam_role.task[each.key == "setup" ? "setup" : "runtime"].arn
  container_definitions    = jsonencode(each.value)

  runtime_platform {
    operating_system_family = "LINUX"
    cpu_architecture        = "ARM64"
  }

  volume {
    name = "tmp"
  }

  dynamic "volume" {
    for_each = each.key == "api" ? ["keys"] : []

    content {
      name = volume.value
    }
  }
}

resource "aws_ecs_service" "demo" {
  for_each        = toset(["api", "worker"])
  name            = each.key
  cluster         = aws_ecs_cluster.demo.id
  task_definition = aws_ecs_task_definition.demo[each.key].arn
  launch_type     = "FARGATE"
  # Nothing runs until the first deployment has pushed the images and prepared the database.
  desired_count                     = 0
  health_check_grace_period_seconds = each.key == "api" ? 60 : null

  network_configuration {
    subnets          = aws_subnet.tasks[*].id
    security_groups  = [aws_security_group.groups[each.key].id]
    assign_public_ip = true
  }

  dynamic "load_balancer" {
    for_each = each.key == "api" ? [aws_lb_target_group.api.arn] : []

    content {
      target_group_arn = load_balancer.value
      container_name   = "api"
      container_port   = 8080
    }
  }

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  lifecycle {
    ignore_changes = [task_definition, desired_count]
  }

  depends_on = [aws_lb_listener.api, aws_iam_role_policy.task]
}
