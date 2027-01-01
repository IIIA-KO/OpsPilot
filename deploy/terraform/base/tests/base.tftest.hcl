# Runs without an AWS account: terraform init -backend=false && terraform test
mock_provider "aws" {
  mock_data "aws_caller_identity" {
    defaults = { account_id = "123456789012" }
  }
  mock_data "aws_iam_policy_document" {
    defaults = { json = "{}" }
  }
  mock_resource "aws_s3_bucket" {
    defaults = { arn = "arn:aws:s3:::state" }
  }
  mock_resource "aws_iam_policy" {
    defaults = { arn = "arn:aws:iam::123456789012:policy/boundary" }
  }
  mock_resource "aws_iam_openid_connect_provider" {
    defaults = { arn = "arn:aws:iam::123456789012:oidc-provider/token.actions.githubusercontent.com" }
  }
}

variables {
  budget_email = "owner@example.com"
}

run "access_of_github" {
  assert {
    condition = alltrue([
      for name, policy in data.aws_iam_policy_document.github : contains(flatten([
        for x in policy.statement[0].condition : x.values if x.variable == "token.actions.githubusercontent.com:sub" && x.test == "StringEquals"
        ]), "${var.repository}:environment:${name}") && anytrue([
        for x in policy.statement[0].condition : x.variable == "token.actions.githubusercontent.com:ref" && x.values == tolist(["refs/heads/main"])
      ])
    ])
    error_message = "Each role must belong to one environment of one repository and to its branch main."
  }

  assert {
    condition = alltrue([
      for action in ["s3:PutObject", "s3:DeleteObject"] : anytrue([
        for x in data.aws_iam_policy_document.infrastructure.statement :
        x.effect == "Deny" && contains(x.actions, action) && contains(x.resources, "arn:aws:s3:::state/base.tfstate*")
      ])
    ])
    error_message = "A workflow must not change the state of this part."
  }

  assert {
    condition = alltrue([
      for x in data.aws_iam_policy_document.infrastructure.statement : length(x.condition) > 0
      if x.effect != "Deny" && (contains(x.actions, "iam:CreateRole") || contains(x.actions, "iam:PutRolePolicy") || contains(x.actions, "iam:PassRole"))
    ])
    error_message = "New roles need the fixed limit, and roles may be passed only to ECS."
  }
}
