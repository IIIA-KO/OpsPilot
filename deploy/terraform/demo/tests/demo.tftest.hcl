# Runs without an AWS account: terraform init -backend=false && terraform test
mock_provider "aws" {
  mock_data "aws_caller_identity" {
    defaults = { account_id = "123456789012" }
  }
  mock_data "aws_availability_zones" {
    defaults = { names = ["eu-north-1a", "eu-north-1b", "eu-north-1c"] }
  }
  mock_data "aws_iam_policy_document" {
    defaults = { json = "{}" }
  }
  mock_resource "aws_iam_role" {
    defaults = { arn = "arn:aws:iam::123456789012:role/mock" }
  }
  mock_resource "aws_lb" {
    defaults = { arn = "arn:aws:elasticloadbalancing:eu-north-1:123456789012:loadbalancer/net/mock/1", dns_name = "balancer.test" }
  }
  mock_resource "aws_lb_target_group" {
    defaults = { arn = "arn:aws:elasticloadbalancing:eu-north-1:123456789012:targetgroup/mock/1" }
  }
  mock_resource "aws_lb_listener" {
    defaults = { arn = "arn:aws:elasticloadbalancing:eu-north-1:123456789012:listener/net/mock/1/1" }
  }
  mock_resource "aws_secretsmanager_secret" {
    defaults = { arn = "arn:aws:secretsmanager:eu-north-1:123456789012:secret:mock" }
  }
  mock_resource "aws_ecs_task_definition" {
    defaults = { arn = "arn:aws:ecs:eu-north-1:123456789012:task-definition/mock:1" }
  }
  mock_resource "aws_cloudfront_function" {
    defaults = { arn = "arn:aws:cloudfront::123456789012:function/mock" }
  }
  mock_resource "aws_db_instance" {
    defaults = {
      address            = "database.test"
      master_user_secret = [{ secret_arn = "arn:aws:secretsmanager:eu-north-1:123456789012:secret:master" }]
    }
  }
}

run "the_demo" {
  assert {
    condition     = !aws_db_instance.demo.publicly_accessible && aws_db_instance.demo.storage_encrypted
    error_message = "The database must be private and encrypted."
  }

  assert {
    condition = alltrue([
      for rule in concat(
        [aws_vpc_security_group_ingress_rule.balancer, aws_vpc_security_group_ingress_rule.api],
        values(aws_vpc_security_group_ingress_rule.database),
      ) : rule.cidr_ipv4 == null && rule.cidr_ipv6 == null
    ])
    error_message = "Nothing may accept connections from an address range."
  }

  assert {
    condition     = aws_lb.demo.internal && aws_lb_target_group.api.preserve_client_ip == "false"
    error_message = "The load balancer must be private, and the API must see its address and not the one of CloudFront."
  }

  assert {
    condition = toset([
      for x in jsondecode(aws_ecs_task_definition.demo["api"].container_definitions)[0].environment :
      x.value if startswith(x.name, "ReverseProxy__TrustedNetworks__")
    ]) == toset(aws_subnet.balancer[*].cidr_block)
    error_message = "The API may believe only the networks of the load balancer."
  }

  assert {
    condition = alltrue(flatten([
      for task in aws_ecs_task_definition.demo : [
        for container in jsondecode(task.container_definitions) : [
          container.readonlyRootFilesystem,
          container.linuxParameters.capabilities.drop == ["ALL"],
          alltrue([for x in try(container.environment, []) : !can(regex("(?i)password=|__key$|connectionstring|_password$", "${x.name}=${x.value}"))]),
        ]
      ]
    ]))
    error_message = "Every container must be read-only without capabilities, and passwords belong into secrets."
  }

  assert {
    condition = alltrue(flatten([
      for name in ["api", "worker"] : [
        for container in jsondecode(aws_ecs_task_definition.demo[name].container_definitions) : [
          for x in container.environment : x.value == "Recorded" if x.name == "Demo__Mode"
        ]
      ]
    ]))
    error_message = "The public demo must show recordings only."
  }

  assert {
    condition     = aws_cloudfront_distribution.demo.default_cache_behavior[0].viewer_protocol_policy == "redirect-to-https"
    error_message = "Visitors must use HTTPS."
  }

  assert {
    condition = toset([
      for x in jsondecode(aws_ecs_task_definition.demo["api"].container_definitions)[0].environment :
      x.value if x.name == "ReverseProxy__ProtocolHeader"
    ]) == toset(aws_cloudfront_origin_request_policy.everything.headers_config[0].headers[0].items)
    error_message = "The API must read the header in which CloudFront reports HTTPS."
  }

  assert {
    condition = (
      aws_cloudfront_distribution.demo.default_cache_behavior[0].origin_request_policy_id == aws_cloudfront_origin_request_policy.everything.id
      && aws_cloudfront_origin_request_policy.everything.headers_config[0].header_behavior == "allViewerAndWhitelistCloudFront"
    )
    error_message = "CloudFront must pass on the headers of the visitor and its own protocol header."
  }
}
