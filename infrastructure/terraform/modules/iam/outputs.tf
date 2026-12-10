output "cluster_role_arn" {
  value      = aws_iam_role.this["cluster"].arn
  depends_on = [aws_iam_role_policy_attachment.managed]
}
output "node_role_arn" {
  value      = aws_iam_role.this["node"].arn
  depends_on = [aws_iam_role_policy_attachment.managed]
}
output "storage_role_arn" {
  value      = aws_iam_role.this["pod"].arn
  depends_on = [aws_iam_role_policy_attachment.managed]
}
