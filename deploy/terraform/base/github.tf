# GitHub gets short-lived access without a stored key. Each role belongs to one GitHub environment, which asks for an
# approval before a workflow may use it.
resource "aws_iam_openid_connect_provider" "github" {
  url            = "https://token.actions.githubusercontent.com"
  client_id_list = ["sts.amazonaws.com"]
}

data "aws_iam_policy_document" "github" {
  for_each = toset(["demo-infrastructure", "demo"])

  statement {
    actions = ["sts:AssumeRoleWithWebIdentity"]

    principals {
      type        = "Federated"
      identifiers = [aws_iam_openid_connect_provider.github.arn]
    }

    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:aud"
      values   = ["sts.amazonaws.com"]
    }

    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:sub"
      values   = ["${var.repository}:environment:${each.key}"]
    }

    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:ref"
      values   = ["refs/heads/main"]
    }
  }
}

resource "aws_iam_role" "infrastructure" {
  name                 = "${local.name}-github-infrastructure"
  assume_role_policy   = data.aws_iam_policy_document.github["demo-infrastructure"].json
  max_session_duration = 7200
}

# Everything except accounts and permissions, which follow below and only for the roles of the demo.
resource "aws_iam_role_policy_attachment" "infrastructure" {
  role       = aws_iam_role.infrastructure.name
  policy_arn = "arn:aws:iam::aws:policy/PowerUserAccess"
}

# The most that a role of the demo can ever do, whatever the workflow writes into it.
resource "aws_iam_policy" "boundary" {
  name   = "${local.name}-boundary"
  policy = data.aws_iam_policy_document.boundary.json
}

data "aws_iam_policy_document" "boundary" {
  statement {
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    actions   = ["ecr:BatchCheckLayerAvailability", "ecr:BatchGetImage", "ecr:GetDownloadUrlForLayer"]
    resources = [for x in aws_ecr_repository.images : x.arn]
  }

  statement {
    actions   = ["logs:CreateLogStream", "logs:PutLogEvents"]
    resources = ["arn:aws:logs:eu-north-1:${local.account}:log-group:/${local.name}:*"]
  }

  statement {
    actions = ["secretsmanager:GetSecretValue"]
    resources = [
      "arn:aws:secretsmanager:eu-north-1:${local.account}:secret:${local.name}/*",
      "arn:aws:secretsmanager:eu-north-1:${local.account}:secret:rds!db-*",
    ]
  }
}

data "aws_iam_policy_document" "infrastructure" {
  statement {
    actions   = ["iam:CreateRole", "iam:PutRolePolicy", "iam:DeleteRolePolicy"]
    resources = ["arn:aws:iam::${local.account}:role/${local.name}-task-*"]

    condition {
      test     = "StringEquals"
      variable = "iam:PermissionsBoundary"
      values   = [aws_iam_policy.boundary.arn]
    }
  }

  statement {
    actions = [
      "iam:DeleteRole", "iam:GetRole", "iam:GetRolePolicy", "iam:ListAttachedRolePolicies",
      "iam:ListInstanceProfilesForRole", "iam:ListRolePolicies", "iam:TagRole", "iam:UntagRole",
    ]
    resources = ["arn:aws:iam::${local.account}:role/${local.name}-task-*"]
  }

  statement {
    actions   = ["iam:PassRole"]
    resources = ["arn:aws:iam::${local.account}:role/${local.name}-task-*"]

    condition {
      test     = "StringEquals"
      variable = "iam:PassedToService"
      values   = ["ecs-tasks.amazonaws.com"]
    }
  }

  # AWS services create these for themselves the first time that an account uses them.
  statement {
    actions   = ["iam:CreateServiceLinkedRole"]
    resources = ["arn:aws:iam::${local.account}:role/aws-service-role/*"]
  }

  # A workflow must not be able to change its own limits or to delete the history of the state.
  statement {
    effect    = "Deny"
    actions   = ["s3:DeleteBucket", "s3:DeleteBucketPolicy", "s3:DeleteObjectVersion", "s3:PutBucket*", "s3:PutLifecycleConfiguration"]
    resources = [aws_s3_bucket.state.arn, "${aws_s3_bucket.state.arn}/*"]
  }

  # An administrator applies this part later and would trust a state that a workflow had changed.
  statement {
    effect    = "Deny"
    actions   = ["s3:DeleteObject", "s3:PutObject"]
    resources = ["${aws_s3_bucket.state.arn}/base.tfstate*"]
  }

  statement {
    effect    = "Deny"
    actions   = ["budgets:ModifyBudget", "sts:AssumeRole"]
    resources = ["*"]
  }
}

resource "aws_iam_role_policy" "infrastructure" {
  name   = "demo"
  role   = aws_iam_role.infrastructure.name
  policy = data.aws_iam_policy_document.infrastructure.json
}

resource "aws_iam_role" "deploy" {
  name               = "${local.name}-github-deploy"
  assume_role_policy = data.aws_iam_policy_document.github["demo"].json
}

data "aws_iam_policy_document" "deploy" {
  statement {
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    actions = [
      "ecr:BatchCheckLayerAvailability", "ecr:BatchGetImage", "ecr:CompleteLayerUpload", "ecr:DescribeImages", "ecr:DescribeImageScanFindings",
      "ecr:GetDownloadUrlForLayer", "ecr:InitiateLayerUpload", "ecr:PutImage", "ecr:UploadLayerPart",
    ]
    resources = [for x in aws_ecr_repository.images : x.arn]
  }

  # AWS cannot limit these three to one name.
  statement {
    actions   = ["ecs:DescribeTaskDefinition", "ecs:RegisterTaskDefinition", "cloudfront:ListDistributions"]
    resources = ["*"]
  }

  statement {
    actions = ["ecs:DescribeServices", "ecs:DescribeTasks", "ecs:RunTask", "ecs:UpdateService"]
    resources = [
      "arn:aws:ecs:eu-north-1:${local.account}:service/${local.name}/*",
      "arn:aws:ecs:eu-north-1:${local.account}:task/${local.name}/*",
      "arn:aws:ecs:eu-north-1:${local.account}:task-definition/${local.name}-*:*",
    ]
  }

  statement {
    actions   = ["iam:PassRole"]
    resources = ["arn:aws:iam::${local.account}:role/${local.name}-task-*"]

    condition {
      test     = "StringEquals"
      variable = "iam:PassedToService"
      values   = ["ecs-tasks.amazonaws.com"]
    }
  }
}

resource "aws_iam_role_policy" "deploy" {
  name   = "demo"
  role   = aws_iam_role.deploy.name
  policy = data.aws_iam_policy_document.deploy.json
}

output "github_variables" {
  description = "The variables that the workflows need. None of them is a secret."
  value = {
    AWS_ACCOUNT_ID = local.account
  }
}
