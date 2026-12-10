output "name" {
  value      = aws_eks_cluster.main.name
  depends_on = [aws_eks_addon.vpc_cni]
}
output "endpoint" { value = aws_eks_cluster.main.endpoint }
output "cluster_security_group_id" { value = aws_eks_cluster.main.vpc_config[0].cluster_security_group_id }
