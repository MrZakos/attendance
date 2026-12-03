import json
import re
import sys
from pathlib import Path

MAIN = "main"
VAULT_MODULE = "vault"
KEY_MODULE = "data-protection-key"
KEY_SETTING = "DataProtection__KeyVaultKeyId"
DEPLOYMENT = "Microsoft.Resources/deployments"
VAULT_TYPE = "Microsoft.KeyVault/vaults"
APP_TYPES = ("Microsoft.App/containerApps", "Microsoft.App/jobs")
VAULT_ROLE_MODULE_SUFFIX = "-roles-vault"
VAULT_READ_ROLE = "4633458b-17de-408a-b874-0445c86b69e6"
VAULT_WRAP_ROLE = "e147488a-f6f5-4113-8e2d-b22465e65bf6"
EXPECTED_VAULT_ROLES = {
    "migrations-roles-vault": sorted([VAULT_READ_ROLE]),
    "api-roles-vault": sorted([VAULT_READ_ROLE, VAULT_WRAP_ROLE]),
    "worker-roles-vault": sorted([VAULT_READ_ROLE]),
}
ROLE_ID = re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", re.IGNORECASE)


def module_of(path):
    return MAIN if path.name == "main.json" else path.parent.name


def resources_of(template, module):
    resources = template.get("resources", [])
    for resource in resources.values() if isinstance(resources, dict) else resources:
        yield resource, module
        if resource.get("type") == DEPLOYMENT:
            yield from resources_of(resource.get("properties", {}).get("template", {}), resource.get("name"))


def secure_parameters(template):
    return {name for name, parameter in template.get("parameters", {}).items() if parameter.get("type", "").lower() == "securestring"}


def check_secure_flow(path, template, problems):
    secure = secure_parameters(template)
    if module_of(path) not in (MAIN, VAULT_MODULE) and secure:
        problems.append(f"{path}: declares secure parameters {sorted(secure)} outside the vault")
    for resource, _ in resources_of(template, module_of(path)):
        if resource.get("type") != DEPLOYMENT or resource.get("name") == VAULT_MODULE:
            continue
        passed = json.dumps(resource.get("properties", {}).get("parameters", {}))
        leaked = sorted(name for name in secure if f"parameters('{name}')" in passed)
        if leaked:
            problems.append(f"{path}: module {resource.get('name')} receives secret values {leaked}")


def check_app(path, module, resource, problems, found):
    configuration = resource.get("properties", {}).get("configuration", {})
    for secret in configuration.get("secrets", []):
        if "value" in secret or not secret.get("keyVaultUrl") or not secret.get("identity"):
            problems.append(f"{path}: {module} secret {secret.get('name')} is not a Key Vault reference with an identity")
        else:
            found["references"].append(f"{module}: {secret.get('name')}")
    for container in resource.get("properties", {}).get("template", {}).get("containers", []):
        if any(variable.get("name") == KEY_SETTING for variable in container.get("env", [])):
            found["key-setting"].append(module)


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


def is_role_assignment(kind):
    return kind == "Microsoft.Authorization/roleAssignments" or kind.endswith("/providers/roleAssignments")


def is_on_vault(resource):
    return VAULT_TYPE in str(resource.get("scope", "")) or str(resource.get("type")).startswith(f"{VAULT_TYPE}/")


def role_id(resource):
    match = ROLE_ID.search(str(resource.get("properties", {}).get("roleDefinitionId", "")))
    return match.group(0).lower() if match else "unknown"


def check_vault_roles(path, granted, role_modules, problems):
    modules = set(granted) | role_modules
    if module_of(path) == MAIN:
        modules |= set(EXPECTED_VAULT_ROLES)
    for module in sorted(modules):
        roles = sorted(granted.get(module, []))
        if module not in EXPECTED_VAULT_ROLES:
            problems.append(f"{path}: {module} is not an expected Key Vault role module; it grants {roles} on the vault")
        elif roles != EXPECTED_VAULT_ROLES[module]:
            problems.append(f"{path}: {module} grants {roles} on the vault, expected exactly {EXPECTED_VAULT_ROLES[module]}")


def check_template(path, problems, found):
    template = json.loads(path.read_text(encoding="utf-8"))
    check_secure_flow(path, template, problems)
    granted = {}
    role_modules = {module_of(path)} if module_of(path).endswith(VAULT_ROLE_MODULE_SUFFIX) else set()
    for resource, module in resources_of(template, module_of(path)):
        kind = str(resource.get("type"))
        if kind in APP_TYPES:
            check_app(path, module, resource, problems, found)
        elif kind == VAULT_TYPE:
            check_vault(path, resource, problems)
        elif kind == f"{VAULT_TYPE}/accessPolicies":
            problems.append(f"{path}: Key Vault access policies are not allowed")
        elif kind == f"{VAULT_TYPE}/keys":
            check_key(path, resource, problems, found)
        elif is_role_assignment(kind) and is_on_vault(resource):
            granted.setdefault(module, []).append(role_id(resource))
        elif kind == DEPLOYMENT and resource.get("name") == KEY_MODULE:
            found["key-module"].append(str(path))
        if kind == DEPLOYMENT and str(resource.get("name")).endswith(VAULT_ROLE_MODULE_SUFFIX):
            role_modules.add(resource.get("name"))
    check_vault_roles(path, granted, role_modules, problems)


def main(folder):
    templates = sorted(Path(folder).rglob("*.json"))
    problems = []
    found = {"references": [], "key": [], "key-module": [], "key-setting": []}
    if not any(module_of(path) == MAIN for path in templates):
        problems.append(f"{folder}: no compiled main.json; run az bicep build on every .bicep file first")
    for path in templates:
        check_template(path, problems, found)
    if not found["references"]:
        problems.append("no container app or job reads a Key Vault secret")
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
