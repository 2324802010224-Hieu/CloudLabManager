param(
  [Parameter(Mandatory)][ValidatePattern('^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+(\.git)?$')][string]$Repository,
  [ValidatePattern('^[a-zA-Z0-9._/-]+$')][string]$Branch = 'main',
  [Parameter(Mandatory)][string]$CalicoManifest,
  [Parameter(Mandatory)][string]$ArgoManifest
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Resolve-Path "$PSScriptRoot/../.."
$context = 'kind-cloudlab'
if (-not ((kind get clusters) -contains 'cloudlab')) {
  kind create cluster --name cloudlab --config "$root/kubernetes/base/kind.yaml"
}
kubectl --context $context apply -f $CalicoManifest
kubectl --context $context wait --for=condition=Ready nodes --all --timeout=360s
kubectl --context $context create namespace argocd --dry-run=client -o yaml | kubectl --context $context apply -f -
kubectl --context $context -n argocd apply --server-side -f $ArgoManifest
kubectl --context $context wait --for=condition=Established crd/applicationsets.argoproj.io --timeout=180s
kubectl --context $context apply -f "$root/kubernetes/base/observer.yaml"
kubectl --context $context apply -f "$root/kubernetes/policies"
(Get-Content -Raw "$root/gitops/applications/classes.yaml.tmpl").Replace('__GITOPS_URL__', $Repository).Replace('__GITOPS_BRANCH__', $Branch) |
  kubectl --context $context apply -f -
