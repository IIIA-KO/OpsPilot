# The hosted demo. It holds nothing that must survive, so it can be destroyed and created again at any time.
terraform {
  required_version = "~> 1.17"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.75"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.7"
    }
  }

  backend "s3" {
    key          = "demo.tfstate"
    region       = "eu-north-1"
    encrypt      = true
    use_lockfile = true
  }
}

provider "aws" {
  region = "eu-north-1"

  default_tags {
    tags = { Project = "opspilot-demo" }
  }
}

data "aws_caller_identity" "current" {}

data "aws_availability_zones" "available" {
  state = "available"
}

locals {
  account  = data.aws_caller_identity.current.account_id
  name     = "opspilot-demo"
  registry = "${local.account}.dkr.ecr.eu-north-1.amazonaws.com/${local.name}"
  zones    = slice(data.aws_availability_zones.available.names, 0, 2)
}

output "address" {
  value = "https://${aws_cloudfront_distribution.demo.domain_name}"
}
