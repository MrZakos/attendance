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
APP_TYPE = "Microsoft.App/containerApps"
JOB_TYPE = "Microsoft.App/jobs"
APP_TYPES = (APP_TYPE, JOB_TYPE)
MANUAL_JOBS = ["migrations"]
CONTAINER_APPS = ["api", "gateway", "worker"]
SINGLE_COPY_APPS = ["worker"]
HTTP_SCALED_APPS = ["api", "gateway"]
UTILIZATION_SCALERS = ("cpu", "memory")
MAX_REPLICAS = 1000
CPU_STEP = 0.25
MAX_CPU = 4
VAULT_APPS = ["migrations", "worker"]
VAULT_ROLE_MODULE_SUFFIX = "-roles-vault"
SQL_ROLE_MODULE_SUFFIX = "-roles-sql"
SQL_ROLE_MODULES = ["migrations-roles-sql"]
DATABASE_CONNECTIONS = {"api": "ConnectionStrings__attendance-api", "worker": "ConnectionStrings__attendance-worker"}
MANAGED_IDENTITY_SIGN_IN = "Authentication=Active Directory Managed Identity;User Id="
SQL_TYPES = ("Microsoft.Sql/servers", "Microsoft.Sql/servers/databases")
DATABASE_REGION = "italynorth"
REGISTRY_PULL_ROLE = "7f951dda-4ed3-4680-a7ca-43fe172d538d"
VAULT_READ_ROLE = "4633458b-17de-408a-b874-0445c86b69e6"
VAULT_WRAP_ROLE = "e147488a-f6f5-4113-8e2d-b22465e65bf6"
EXPECTED_ROLES = {
    "aca": sorted([(REGISTRY_PULL_ROLE, REGISTRY_TYPE)]),
    "migrations-roles-vault": sorted([(VAULT_READ_ROLE, VAULT_TYPE)]),
    "api-roles-vault": sorted([(VAULT_WRAP_ROLE, VAULT_TYPE)]),
    "worker-roles-vault": sorted([(VAULT_READ_ROLE, VAULT_TYPE)]),
}
ROLE_ID = re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", re.IGNORECASE)
RESOURCE_SCOPE = re.compile(r"^\[resourceId\('([^']+)', parameters\('[^']+'\)\)\]$")
JSON_NUMBER = re.compile(r"^\[json\('([0-9.]+)'\)\]$")
MEMORY_GI = re.compile(r"^([0-9.]+)Gi$")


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


def check_database_connection(path, module, container, problems, found):
    for variable in container.get("env", []):
        name, value = variable.get("name", ""), json.dumps(variable)
        if name == "AZURE_CLIENT_ID" and module in DATABASE_CONNECTIONS:
            if variable.get("value") == f"[parameters('{module}_identity_outputs_clientid')]":
                found["client-ids"].append(module)
            else:
                problems.append(f"{path}: {module} AZURE_CLIENT_ID must be its own identity's client id, found {value}")
        if name.startswith("ConnectionStrings__") and "password" in value.lower():
            problems.append(f"{path}: {module} {name} carries a password")
        if name != DATABASE_CONNECTIONS.get(module):
            continue
        if "secretRef" in variable or MANAGED_IDENTITY_SIGN_IN not in value or f"parameters('{module}_identity_outputs_clientid')" not in value:
            problems.append(f"{path}: {module} must sign in to the database with its own managed identity, found {value}")
        else:
            found["database-connections"].append(module)


def check_app(path, module, resource, problems, found):
    configuration = resource.get("properties", {}).get("configuration", {})
    if ((configuration.get("runtime") or {}).get("dotnet") or {}).get("autoConfigureDataProtection"):
        problems.append(f"{path}: {module} must not turn on Container Apps' autoConfigureDataProtection; the API keeps its own key ring")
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
        check_database_connection(path, module, container, problems, found)


def number_of(value):
    if isinstance(value, (int, float)) and not isinstance(value, bool):
        return float(value)
    match = JSON_NUMBER.match(str(value))
    return float(match.group(1)) if match else None


def check_size(path, module, resource, problems):
    cpu = memory = 0.0
    for container in resource.get("properties", {}).get("template", {}).get("containers", []):
        resources = container.get("resources", {})
        container_cpu = number_of(resources.get("cpu"))
        container_memory = MEMORY_GI.match(str(resources.get("memory", "")))
        if container_cpu is None or container_memory is None:
            problems.append(f"{path}: {module} container {container.get('name')} must set its CPU and its memory in Gi")
            return
        cpu += container_cpu
        memory += float(container_memory.group(1))
    if not (CPU_STEP <= cpu <= MAX_CPU and (cpu / CPU_STEP).is_integer() and memory == 2 * cpu):
        problems.append(
            f"{path}: {module} asks for {cpu} CPU and {memory}Gi in all, not a Consumption pair "
            f"({CPU_STEP} to {MAX_CPU} CPU in steps of {CPU_STEP}, memory twice the CPU)"
        )


def is_whole(value, low, high=None):
    if not isinstance(value, str) or not value.isascii() or not value.isdigit():
        return False
    return int(value) >= low and (high is None or int(value) <= high)


def check_scale(path, module, resource, problems):
    scale = resource.get("properties", {}).get("template", {}).get("scale") or {}
    low, high = scale.get("minReplicas"), scale.get("maxReplicas")
    if type(low) is not int or type(high) is not int or low < 1 or high < low or high > MAX_REPLICAS:
        problems.append(f"{path}: {module} must set minReplicas to at least 1 and maxReplicas from there to {MAX_REPLICAS}, found {low} and {high}")
    elif module in SINGLE_COPY_APPS and (low, high) != (1, 1):
        problems.append(f"{path}: {module} must run exactly one copy, found {low} to {high}")
    rules = scale.get("rules") or []
    for rule in rules:
        custom = rule.get("custom") or {}
        metadata = custom.get("metadata") or {}
        if str(custom.get("type")).lower() in UTILIZATION_SCALERS and (metadata.get("type") != "Utilization" or not is_whole(metadata.get("value"), 1, 100)):
            problems.append(f"{path}: {module} rule {rule.get('name')} must target a Utilization value from 1 to 100")
    requests = [((rule.get("http") or {}).get("metadata") or {}).get("concurrentRequests") for rule in rules if "http" in rule]
    if module in HTTP_SCALED_APPS and not any(is_whole(value, 1) for value in requests):
        problems.append(f"{path}: {module} must grow on an HTTP rule with a whole concurrentRequests of at least 1, found {requests}")


def check_job(path, module, resource, problems):
    configuration = resource.get("properties", {}).get("configuration", {})
    trigger = configuration.get("manualTriggerConfig") or {}
    if configuration.get("triggerType") != "Manual" or trigger.get("parallelism") != 1 or trigger.get("replicaCompletionCount") != 1:
        problems.append(f"{path}: job {module} must be started by hand and run one replica to completion")
    timeout, retries = configuration.get("replicaTimeout"), configuration.get("replicaRetryLimit")
    if type(timeout) is not int or timeout < 1 or type(retries) is not int or retries < 0:
        problems.append(f"{path}: job {module} must set its replicaTimeout and replicaRetryLimit, found {timeout} and {retries}")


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
            check_size(path, module, resource, problems)
            if kind == JOB_TYPE:
                check_job(path, module, resource, problems)
                found["jobs"].append(module)
            else:
                check_scale(path, module, resource, problems)
                found["apps"].append(module)
        elif kind in SQL_TYPES and not resource.get("existing"):
            found["sql"].append((kind, str(resource.get("name"))))
            if resource.get("location") != DATABASE_REGION:
                problems.append(f"{path}: {kind} {resource.get('name')} must be in {DATABASE_REGION}, where the subscription may create Azure SQL, found {resource.get('location')}")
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
        elif kind == DEPLOYMENT and str(resource.get("name")).endswith(SQL_ROLE_MODULE_SUFFIX):
            found["sql-role-modules"].append(resource.get("name"))
        elif kind == DEPLOYMENT and str(resource.get("name")).endswith(VAULT_ROLE_MODULE_SUFFIX):
            role_modules.add(resource.get("name"))
            check_role_principal(path, resource, problems)
    check_roles(path, granted, role_modules, problems)


def main(folder):
    templates = sorted(Path(folder).rglob("*.json"))
    problems = []
    found = {"references": [], "key": [], "key-module": [], "key-setting": [], "apps": [], "jobs": [], "sql-role-modules": [], "database-connections": [], "client-ids": [], "sql": []}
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
    if sorted(found["jobs"]) != MANUAL_JOBS:
        problems.append(f"the container app jobs must be exactly {MANUAL_JOBS}, found {sorted(found['jobs'])}")
    if sorted(kind for kind, _ in set(found["sql"])) != sorted(SQL_TYPES):
        problems.append(f"expected one SQL server and one database, found {sorted(set(found['sql']))}")
    if sorted(found["sql-role-modules"]) != SQL_ROLE_MODULES:
        problems.append(f"only {SQL_ROLE_MODULES} may grant database roles (Aspire's db_owner script), found {sorted(found['sql-role-modules'])}")
    if sorted(found["client-ids"]) != sorted(DATABASE_CONNECTIONS):
        problems.append(f"{sorted(DATABASE_CONNECTIONS)} must each set AZURE_CLIENT_ID to their own identity's client id, found {sorted(found['client-ids'])}")
    if sorted(found["database-connections"]) != sorted(DATABASE_CONNECTIONS):
        problems.append(f"{sorted(DATABASE_CONNECTIONS)} must each sign in to the database with a managed identity, found {sorted(found['database-connections'])}")
    if sorted(found["apps"]) != CONTAINER_APPS:
        problems.append(f"the container apps must be exactly {CONTAINER_APPS}, found {sorted(found['apps'])}")
    for module, secret in found["references"]:
        print(f"Key Vault reference: {module}: {secret}")
    for problem in problems:
        print(f"::error::{problem}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "artifacts/publish"))
