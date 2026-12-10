locals {
  services = { cluster = "eks.amazonaws.com", node = "ec2.amazonaws.com", pod = "pods.eks.amazonaws.com" }
  aws_managed = {
    cluster = "AmazonEKSClusterPolicy"
    worker  = "AmazonEKSWorkerNodePolicy"
    cni     = "AmazonEKS_CNI_Policy"
    ecr     = "AmazonEC2ContainerRegistryReadOnly"
    storage = "service-role/AmazonEBSCSIDriverPolicy"
  }
  policy_role = { cluster = "cluster", worker = "node", cni = "node", ecr = "node", storage = "pod" }
}

data "aws_partition" "current" {}

resource "aws_iam_role" "this" {
  for_each = local.services
  name     = "${var.name}-${each.key}"
  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Principal = { Service = each.value }
      Action    = each.key == "pod" ? ["sts:AssumeRole", "sts:TagSession"] : ["sts:AssumeRole"]
    }]
  })
}

resource "aws_iam_role_policy_attachment" "managed" {
  for_each   = local.aws_managed
  role       = aws_iam_role.this[local.policy_role[each.key]].name
  policy_arn = "arn:${data.aws_partition.current.partition}:iam::aws:policy/${each.value}"
}
