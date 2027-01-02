# The visitor talks HTTPS to CloudFront, and CloudFront reaches the private load balancer inside the network of AWS.
# A network load balancer passes the headers on unchanged, so X-Forwarded-For ends with the address of the visitor.
resource "aws_lb" "demo" {
  name               = local.name
  load_balancer_type = "network"
  internal           = true
  subnets            = aws_subnet.balancer[*].id
  security_groups    = [aws_security_group.groups["balancer"].id]

  # There is one API container, which may run in the other zone.
  enable_cross_zone_load_balancing = true
}

resource "aws_lb_target_group" "api" {
  name                 = "${local.name}-api"
  vpc_id               = aws_vpc.demo.id
  target_type          = "ip"
  protocol             = "TCP"
  port                 = 8080
  deregistration_delay = 30
  # The API then sees an address of the load balancer, which it trusts. The visitor is in X-Forwarded-For.
  preserve_client_ip = false

  health_check {
    protocol            = "HTTP"
    path                = "/health/ready"
    interval            = 10
    timeout             = 5
    healthy_threshold   = 2
    unhealthy_threshold = 3
  }
}

resource "aws_lb_listener" "api" {
  load_balancer_arn = aws_lb.demo.arn
  protocol          = "TCP"
  port              = 80

  default_action {
    type             = "forward"
    target_group_arn = aws_lb_target_group.api.arn
  }
}

resource "aws_cloudfront_vpc_origin" "demo" {
  vpc_origin_endpoint_config {
    name                   = local.name
    arn                    = aws_lb.demo.arn
    http_port              = 80
    https_port             = 443
    origin_protocol_policy = "http-only"

    origin_ssl_protocols {
      items    = ["TLSv1.2"]
      quantity = 1
    }
  }

  # It needs a load balancer that is ready and a network with an internet gateway.
  depends_on = [aws_lb_listener.api, aws_internet_gateway.demo]
}

# The health checks need no sign-in, so they stay private.
resource "aws_cloudfront_function" "hide_health" {
  name    = "${local.name}-hide-health"
  runtime = "cloudfront-js-2.0"
  code    = <<-JS
    function handler(event) {
      var path = event.request.uri.toLowerCase();
      if (path === '/health' || path.startsWith('/health/') || path.includes('%') || path.includes('/.')) {
        return { statusCode: 404, statusDescription: 'Not Found' };
      }
      return event.request;
    }
  JS
}

data "aws_cloudfront_cache_policy" "none" {
  name = "Managed-CachingDisabled"
}

# CloudFront removes X-Forwarded-Proto and offers this header instead. The ready-made policy for it would also send
# the location of the visitor.
resource "aws_cloudfront_origin_request_policy" "everything" {
  name = "${local.name}-everything"

  headers_config {
    header_behavior = "allViewerAndWhitelistCloudFront"

    headers {
      items = ["CloudFront-Forwarded-Proto"]
    }
  }

  cookies_config {
    cookie_behavior = "all"
  }

  query_strings_config {
    query_string_behavior = "all"
  }
}

resource "aws_cloudfront_distribution" "demo" {
  comment         = "OpsPilot demo"
  enabled         = true
  is_ipv6_enabled = true
  http_version    = "http2and3"
  price_class     = "PriceClass_100"

  origin {
    origin_id   = "api"
    domain_name = aws_lb.demo.dns_name

    vpc_origin_config {
      vpc_origin_id = aws_cloudfront_vpc_origin.demo.id
    }
  }

  default_cache_behavior {
    target_origin_id         = "api"
    viewer_protocol_policy   = "redirect-to-https"
    allowed_methods          = ["GET", "HEAD", "OPTIONS", "PUT", "POST", "PATCH", "DELETE"]
    cached_methods           = ["GET", "HEAD"]
    compress                 = true
    cache_policy_id          = data.aws_cloudfront_cache_policy.none.id
    origin_request_policy_id = aws_cloudfront_origin_request_policy.everything.id

    function_association {
      event_type   = "viewer-request"
      function_arn = aws_cloudfront_function.hide_health.arn
    }
  }

  restrictions {
    geo_restriction {
      restriction_type = "none"
    }
  }

  viewer_certificate {
    cloudfront_default_certificate = true
  }
}
