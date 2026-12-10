output "cluster" { value = module.eks.name }
output "endpoint" { value = module.eks.endpoint }
output "vpc" { value = module.vpc.id }
output "private_subnets" { value = module.vpc.private_subnets }
output "node_group" { value = module.nodes.name }
