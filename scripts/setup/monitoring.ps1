param(
  [string]$Context = 'kind-cloudlab',
  [Parameter(Mandatory)][string]$PrometheusChartVersion,
  [Parameter(Mandatory)][string]$OpenCostChartVersion
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
kubectl --context $Context -n monitoring get secret cloudlab-grafana -o name
if ($LASTEXITCODE) { throw 'Tạo Secret cloudlab-grafana trong namespace monitoring trước.' }
helm repo add prometheus-community https://prometheus-community.github.io/helm-charts
helm repo add opencost https://opencost.github.io/opencost-helm-chart
helm repo update
helm upgrade --install cloudlab prometheus-community/kube-prometheus-stack --kube-context $Context --namespace monitoring --version $PrometheusChartVersion -f "$root/kubernetes/monitoring/prometheus-values.yaml"
if ($LASTEXITCODE) { throw 'Cài kube-prometheus-stack không thành công.' }
helm upgrade --install opencost opencost/opencost --kube-context $Context --namespace monitoring --version $OpenCostChartVersion -f "$root/kubernetes/monitoring/opencost-values.yaml" --set opencost.prometheus.internal.serviceName=cloudlab-kube-prometheus-s-prometheus
if ($LASTEXITCODE) { throw 'Cài OpenCost không thành công.' }
