resource "aws_vpc" "demo" {
  cidr_block           = "10.20.0.0/16"
  enable_dns_hostnames = true
  tags                 = { Name = local.name }
}

resource "aws_internet_gateway" "demo" {
  vpc_id = aws_vpc.demo.id
}

# The containers have a public address for outgoing traffic only, because a NAT gateway costs more than the whole
# application. Their security groups let nobody in from the internet.
resource "aws_subnet" "tasks" {
  count             = 2
  vpc_id            = aws_vpc.demo.id
  availability_zone = local.zones[count.index]
  cidr_block        = cidrsubnet(aws_vpc.demo.cidr_block, 8, count.index)
  tags              = { Name = "${local.name}-tasks-${count.index}" }
}

resource "aws_route_table" "tasks" {
  vpc_id = aws_vpc.demo.id

  route {
    cidr_block = "0.0.0.0/0"
    gateway_id = aws_internet_gateway.demo.id
  }
}

resource "aws_route_table_association" "tasks" {
  count          = 2
  subnet_id      = aws_subnet.tasks[count.index].id
  route_table_id = aws_route_table.tasks.id
}

# Only the load balancer lives here: the API believes every address in these networks about who the visitor is.
resource "aws_subnet" "balancer" {
  count             = 2
  vpc_id            = aws_vpc.demo.id
  availability_zone = local.zones[count.index]
  cidr_block        = cidrsubnet(aws_vpc.demo.cidr_block, 8, 10 + count.index)
  tags              = { Name = "${local.name}-balancer-${count.index}" }
}

resource "aws_subnet" "database" {
  count             = 2
  vpc_id            = aws_vpc.demo.id
  availability_zone = local.zones[count.index]
  cidr_block        = cidrsubnet(aws_vpc.demo.cidr_block, 8, 20 + count.index)
  tags              = { Name = "${local.name}-database-${count.index}" }
}

resource "aws_security_group" "groups" {
  for_each = {
    balancer = "Load balancer: only CloudFront may connect"
    api      = "API: only the load balancer may connect"
    worker   = "Worker and database setup: nobody may connect"
    database = "Database: only the application may connect"
  }

  name        = "${local.name}-${each.key}"
  description = each.value
  vpc_id      = aws_vpc.demo.id
  tags        = { Name = "${local.name}-${each.key}" }
}

data "aws_ec2_managed_prefix_list" "cloudfront" {
  name = "com.amazonaws.global.cloudfront.origin-facing"
}

resource "aws_vpc_security_group_ingress_rule" "balancer" {
  security_group_id = aws_security_group.groups["balancer"].id
  prefix_list_id    = data.aws_ec2_managed_prefix_list.cloudfront.id
  ip_protocol       = "tcp"
  from_port         = 80
  to_port           = 80
}

resource "aws_vpc_security_group_egress_rule" "balancer" {
  security_group_id            = aws_security_group.groups["balancer"].id
  referenced_security_group_id = aws_security_group.groups["api"].id
  ip_protocol                  = "tcp"
  from_port                    = 8080
  to_port                      = 8080
}

resource "aws_vpc_security_group_ingress_rule" "api" {
  security_group_id            = aws_security_group.groups["api"].id
  referenced_security_group_id = aws_security_group.groups["balancer"].id
  ip_protocol                  = "tcp"
  from_port                    = 8080
  to_port                      = 8080
}

resource "aws_vpc_security_group_ingress_rule" "database" {
  for_each                     = toset(["api", "worker"])
  security_group_id            = aws_security_group.groups["database"].id
  referenced_security_group_id = aws_security_group.groups[each.key].id
  ip_protocol                  = "tcp"
  from_port                    = 5432
  to_port                      = 5432
}

resource "aws_vpc_security_group_egress_rule" "database" {
  for_each                     = toset(["api", "worker"])
  security_group_id            = aws_security_group.groups[each.key].id
  referenced_security_group_id = aws_security_group.groups["database"].id
  ip_protocol                  = "tcp"
  from_port                    = 5432
  to_port                      = 5432
}

# The images, the secrets and the logs of AWS.
resource "aws_vpc_security_group_egress_rule" "aws" {
  for_each          = toset(["api", "worker"])
  security_group_id = aws_security_group.groups[each.key].id
  cidr_ipv4         = "0.0.0.0/0"
  ip_protocol       = "tcp"
  from_port         = 443
  to_port           = 443
}
