variable "region" { type = string }
variable "name" {
  type    = string
  default = "cloudlab-research"
}
variable "zones" {
  type = set(string)
  validation {
    condition     = length(var.zones) >= 2 && length(var.zones) <= 3
    error_message = "Select two or three availability zones in the research region."
  }
}
variable "cidr" {
  type    = string
  default = "10.70.0.0/16"
}
variable "kubernetes_version" { type = string }
variable "operator_role_arn" { type = string }
variable "operator_cidrs" {
  type = list(string)
  validation {
    condition = length(var.operator_cidrs) > 0 && alltrue([
      for cidr in var.operator_cidrs : can(cidrhost(cidr, 0)) && cidr != "0.0.0.0/0" && cidr != "::/0"
    ])
    error_message = "Provide restricted operator CIDRs."
  }
}
variable "instance_type" {
  type    = string
  default = "m6i.large"
}
variable "nodes" {
  type    = number
  default = 2
  validation {
    condition     = var.nodes >= 1 && var.nodes <= 8 && floor(var.nodes) == var.nodes
    error_message = "Choose a fixed integer node count between 1 and 8."
  }
}
variable "node_disk_gib" {
  type    = number
  default = 30
}
variable "log_retention_days" {
  type    = number
  default = 14
}
variable "monthly_budget_usd" {
  type    = number
  default = 100
}
variable "budget_email" {
  type    = string
  default = null
}
