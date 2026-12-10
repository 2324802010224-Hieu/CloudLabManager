locals {
  tags = {
    Project     = "CloudLabManager"
    Environment = var.name
    ManagedBy   = "Terraform"
  }
  zones = { for index, zone in sort(var.zones) : zone => index }
}

module "vpc" {
  source = "../../modules/vpc"
  name   = var.name
  cidr   = var.cidr
  zones  = local.zones
}

module "iam" {
  source = "../../modules/iam"
  name   = var.name
}

resource "aws_cloudwatch_log_group" "eks" {
  name              = "/aws/eks/${var.name}/cluster"
  retention_in_days = var.log_retention_days
}

module "eks" {
  source             = "../../modules/eks"
  name               = var.name
  vpc                = module.vpc.id
  subnets            = module.vpc.private_subnets
  role_arn           = module.iam.cluster_role_arn
  admin_arn          = var.operator_role_arn
  kubernetes_version = var.kubernetes_version
  allowed_api_cidrs  = var.operator_cidrs
  depends_on         = [aws_cloudwatch_log_group.eks]
}

module "nodes" {
  source        = "../../modules/node-group"
  cluster       = module.eks.name
  role_arn      = module.iam.node_role_arn
  subnets       = module.vpc.private_subnets
  instance_type = var.instance_type
  nodes         = var.nodes
  disk_gib      = var.node_disk_gib
  tags          = local.tags
}

resource "aws_eks_addon" "storage" {
  cluster_name = module.eks.name
  addon_name   = "aws-ebs-csi-driver"
  pod_identity_association {
    role_arn        = module.iam.storage_role_arn
    service_account = "ebs-csi-controller-sa"
  }
  depends_on = [module.nodes]
}

resource "aws_budgets_budget" "research" {
  count        = var.budget_email == null ? 0 : 1
  name         = "${var.name}-monthly"
  budget_type  = "COST"
  limit_amount = tostring(var.monthly_budget_usd)
  limit_unit   = "USD"
  time_unit    = "MONTHLY"
  cost_filter {
    name   = "TagKeyValue"
    values = ["user:Project$CloudLabManager"]
  }
  notification {
    comparison_operator        = "GREATER_THAN"
    threshold                  = 80
    threshold_type             = "PERCENTAGE"
    notification_type          = "ACTUAL"
    subscriber_email_addresses = [var.budget_email]
  }
}
