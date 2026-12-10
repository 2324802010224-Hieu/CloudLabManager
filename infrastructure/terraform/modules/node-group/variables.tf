variable "cluster" { type = string }
variable "role_arn" { type = string }
variable "subnets" { type = list(string) }
variable "instance_type" { type = string }
variable "nodes" { type = number }
variable "disk_gib" { type = number }
variable "tags" { type = map(string) }
