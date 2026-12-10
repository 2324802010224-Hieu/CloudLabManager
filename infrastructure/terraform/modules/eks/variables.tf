variable "name" { type = string }
variable "vpc" { type = string }
variable "subnets" { type = list(string) }
variable "role_arn" { type = string }
variable "admin_arn" { type = string }
variable "kubernetes_version" { type = string }
variable "allowed_api_cidrs" { type = list(string) }
