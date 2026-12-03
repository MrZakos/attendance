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
REGISTRY_TYPE = "Microsoft.ContainerRegistry/registries"
APP_TYPES = ("Microsoft.App/containerApps", "Microsoft.App/jobs")
VAULT_APPS = ["api", "migrations", "worker"]
VAULT_ROLE_MODULE_SUFFIX = "-roles-vault"
REGISTRY_PULL_ROLE = "7f951dda-4ed3-4680-a7ca-43fe172d538d"
VAULT_READ_ROLE = "4633458b-17de-408a-b874-0445c86b69e6"
VAULT_WRAP_ROLE = "e147488a-f6f5-4113-8e2d-b22465e65bf6"
EXPECTED_ROLES = {
    "aca": sorted([(REGISTRY_PULL_ROLE, REGISTRY_TYPE)]),
    "migrations-roles-vault": sorted([(VAULT_READ_ROLE, VAULT_TYPE)]),
    "api-roles-vault": sorted([(VAULT_READ_ROLE, VAULT_TYPE), (VAULT_WRAP_ROLE, VAULT_TYPE)]),
    "worker-roles-vault": sorted([(VAULT_READ_ROLE, VAULT_TYPE)]),
}
ROLE_ID = re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", re.IGNORECASE)
RESOURCE_SCOPE = re.compile(r"^\[resourceId\('([^']+)', parameters\('[^']+'\)\)\]$")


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


def own_identity(module):
    return f"[parameters('{module.replace('-', '_')}_identity_outputs_id')]"


def check_app(path, module, resource, problems, found):
    configuration = resource.get("properties", {}).get("configuration", {})
    for secret in configuration.get("secrets", []):
        if "value" in secret or not secret.get("keyVaultUrl") or not secret.get("identity"):
            problems.append(f"{path}: {module} secret {secret.get('name')} is not a Key Vault reference with an identity")
        elif secret.get("identity") != own_identity(module):
            problems.append(f"{path}: {module} secret {secret.get('name')} is read with {secret.get('identity')}, not the app's own identity")
        else:
            found["references"].append((module, secret.get("name")))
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


def check_role_principal(path, resource, problems):
    app = str(resource.get("name")).removesuffix(VAULT_ROLE_MODULE_SUFFIX)
    principal = json.dumps(resource.get("properties", {}).get("parameters", {}).get("principalId", {}))
    if f"'{DEPLOYMENT}', '{app}-identity')" not in principal:
        problems.append(f"{path}: {resource.get('name')} must grant its roles to the {app}-identity module's principal")


def is_role_assignment(kind):
    return kind == "Microsoft.Authorization/roleAssignments" or kind.endswith("/providers/roleAssignments")


def grant_of(resource):
    role = ROLE_ID.search(str(resource.get("properties", {}).get("roleDefinitionId", "")))
    scope = RESOURCE_SCOPE.match(str(resource.get("scope", "")))
    return (role.group(0).lower() if role else "unknown role", scope.group(1) if scope else f"scope {resource.get('scope', 'of the deployment')}")


def check_roles(path, granted, role_modules, problems):
    modules = set(granted) | role_modules
    if module_of(path) == MAIN:
        modules |= set(EXPECTED_ROLES)
    for module in sorted(modules):
        grants = sorted(granted.get(module, []))
        if grants != EXPECTED_ROLES.get(module):
            problems.append(f"{path}: {module} grants {grants}, expected exactly {EXPECTED_ROLES.get(module, [])}")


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
        elif is_role_assignment(kind):
            granted.setdefault(module, []).append(grant_of(resource))
        elif kind == DEPLOYMENT and resource.get("name") == KEY_MODULE:
            found["key-module"].append(str(path))
        elif kind == DEPLOYMENT and str(resource.get("name")).endswith(VAULT_ROLE_MODULE_SUFFIX):
            role_modules.add(resource.get("name"))
            check_role_principal(path, resource, problems)
    check_roles(path, granted, role_modules, problems)


def main(folder):
    templates = sorted(Path(folder).rglob("*.json"))
    problems = []
    found = {"references": [], "key": [], "key-module": [], "key-setting": []}
    if not any(module_of(path) == MAIN for path in templates):
        problems.append(f"{folder}: no compiled main.json; run az bicep build on every .bicep file first")
    for path in templates:
        check_template(path, problems, found)
    reading = sorted({module for module, _ in found["references"]})
    if reading != VAULT_APPS:
        problems.append(f"Key Vault references must be read by exactly {VAULT_APPS}, found {reading}")
    if not found["key"] or not found["key-module"]:
        problems.append(f"the {KEY_MODULE} template is missing from the deployment")
    if found["key-setting"] != ["api"]:
        problems.append(f"{KEY_SETTING} must reach the api only, found {found['key-setting']}")
    for module, secret in found["references"]:
        print(f"Key Vault reference: {module}: {secret}")
    for problem in problems:
        print(f"::error::{problem}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "artifacts/publish"))
