import json
import sys
from pathlib import Path

VAULT_MODULE = "vault"
KEY_MODULE = "data-protection-key"
KEY_SETTING = "DataProtection__KeyVaultKeyId"
VAULT_ADMINISTRATOR_ROLE = "00482a5a-887f-4fb3-b363-3b7fe8e74483"
DEPLOYMENT = "Microsoft.Resources/deployments"


def resources_of(template):
    resources = template.get("resources", [])
    for resource in resources.values() if isinstance(resources, dict) else resources:
        yield resource
        if resource.get("type") == DEPLOYMENT:
            yield from resources_of(resource.get("properties", {}).get("template", {}))


def secure_parameters(template):
    return {name for name, parameter in template.get("parameters", {}).items() if parameter.get("type", "").lower() == "securestring"}


def check_secure_flow(path, template, problems):
    secure = secure_parameters(template)
    if path.name != "main.json" and path.parent.name != VAULT_MODULE and secure:
        problems.append(f"{path}: declares secure parameters {sorted(secure)} outside the vault")
    for resource in resources_of(template):
        if resource.get("type") != DEPLOYMENT or resource.get("name") == VAULT_MODULE:
            continue
        passed = json.dumps(resource.get("properties", {}).get("parameters", {}))
        leaked = sorted(name for name in secure if f"parameters('{name}')" in passed)
        if leaked:
            problems.append(f"{path}: module {resource.get('name')} receives secret values {leaked}")


def check_container_app(path, resource, problems, found):
    configuration = resource.get("properties", {}).get("configuration", {})
    for secret in configuration.get("secrets", []):
        if "value" in secret or not secret.get("keyVaultUrl") or not secret.get("identity"):
            problems.append(f"{path}: secret {secret.get('name')} is not a Key Vault reference with an identity")
        else:
            found["references"].append(f"{path.parent.name}: {secret.get('name')}")
    for container in resource.get("properties", {}).get("template", {}).get("containers", []):
        if any(variable.get("name") == KEY_SETTING for variable in container.get("env", [])):
            found["key-setting"].append(path.parent.name)


def check_vault(path, resource, problems):
    if resource.get("existing"):
        return
    properties = resource.get("properties", {})
    if properties.get("enableRbacAuthorization") is not True or properties.get("accessPolicies"):
        problems.append(f"{path}: Key Vault {resource.get('name')} must use RBAC only")


def check_key(path, resource, problems, found):
    properties = resource.get("properties", {})
    if not str(resource.get("name")).endswith("'data-protection')]"):
        problems.append(f"{path}: unexpected Key Vault key {resource.get('name')}")
    elif properties.get("kty") != "RSA" or properties.get("keySize") != 3072 or sorted(properties.get("keyOps", [])) != ["unwrapKey", "wrapKey"]:
        problems.append(f"{path}: the data-protection key must be RSA 3072 limited to wrapKey and unwrapKey")
    else:
        found["key"].append(str(path))


def check_template(path, problems, found):
    template = json.loads(path.read_text(encoding="utf-8"))
    check_secure_flow(path, template, problems)
    for resource in resources_of(template):
        kind = resource.get("type")
        if kind == "Microsoft.App/containerApps":
            check_container_app(path, resource, problems, found)
        elif kind == "Microsoft.KeyVault/vaults":
            check_vault(path, resource, problems)
        elif kind == "Microsoft.KeyVault/vaults/accessPolicies":
            problems.append(f"{path}: Key Vault access policies are not allowed")
        elif kind == "Microsoft.KeyVault/vaults/keys":
            check_key(path, resource, problems, found)
        elif kind == "Microsoft.Authorization/roleAssignments" and VAULT_ADMINISTRATOR_ROLE in json.dumps(resource):
            problems.append(f"{path}: assigns Key Vault Administrator")
        elif kind == DEPLOYMENT and resource.get("name") == KEY_MODULE:
            found["key-module"].append(str(path))


def main(folder):
    templates = sorted(Path(folder).rglob("*.json"))
    problems = []
    found = {"references": [], "key": [], "key-module": [], "key-setting": []}
    if not templates:
        problems.append(f"{folder}: no compiled templates; run az bicep build on every .bicep file first")
    for path in templates:
        check_template(path, problems, found)
    if not found["references"]:
        problems.append("no container app reads a Key Vault secret")
    if not found["key"] or not found["key-module"]:
        problems.append(f"the {KEY_MODULE} template is missing from the deployment")
    if found["key-setting"] != ["api"]:
        problems.append(f"{KEY_SETTING} must reach the api only, found {found['key-setting']}")
    for line in found["references"]:
        print(f"Key Vault reference: {line}")
    for problem in problems:
        print(f"::error::{problem}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "artifacts/publish"))
