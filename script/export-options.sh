#!/usr/bin/env bash
set -euo pipefail

# Run from any directory. Requires Bash and the .NET 10 SDK.
root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
output="${1:-$root/appsettings.sample.json}"
temporary="$(mktemp -d)"
trap 'rm -rf -- "$temporary"' EXIT

# dotnet-install installs outside PATH by default. IDE terminals may also have
# inherited PATH before a system SDK was installed.
if ! command -v dotnet >/dev/null 2>&1; then
    for directory in "${DOTNET_ROOT:-}" "${HOME:-}/.dotnet" \
        /usr/share/dotnet /usr/local/share/dotnet '/c/Program Files/dotnet'; do
        [[ -n "$directory" ]] || continue
        if [[ -x "$directory/dotnet" || -x "$directory/dotnet.exe" ]]; then
            export PATH="$directory:$PATH"
            break
        fi
    done
fi
if ! command -v dotnet >/dev/null 2>&1; then
    cat >&2 <<EOF
Cannot find dotnet in this Bash environment. Install the .NET 10 SDK or add its directory to PATH.
For Linux/WSL/macOS, run:
  bash "$root/script/dotnet-install.sh" --channel 10.0
Then rerun this script; it also checks DOTNET_ROOT and ~/.dotnet.
On Windows, use Git Bash to access the Windows SDK. WSL needs a Linux SDK installed inside WSL.
EOF
    exit 1
fi
if ! dotnet --list-sdks | grep -q '^10\.'; then
    echo 'The .NET 10 SDK is required; dotnet was found but no .NET 10 SDK is installed.' >&2
    exit 1
fi

# Build every project, including projects not yet added to the solution.
while IFS= read -r -d '' project; do
    dotnet build "$project" --configuration Release --nologo --verbosity quiet >&2
    dotnet msbuild "$project" -nologo -verbosity:quiet \
        -property:Configuration=Release -getProperty:TargetPath >> "$temporary/assemblies.txt"
done < <(find "$root" -type d \( -name .git -o -name bin -o -name obj \) -prune \
    -o -type f -name '*.csproj' -print0)

if [[ ! -s "$temporary/assemblies.txt" ]]; then
    echo 'No project assemblies found.' >&2
    exit 1
fi

cat > "$temporary/Export.csproj" <<'PROJECT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
PROJECT

cat > "$temporary/Program.cs" <<'CSHARP'
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

var paths = File.ReadAllLines(args[0]).Select(p => p.Trim()).Where(p => p.Length > 0)
    .Select(Path.GetFullPath).Distinct().Order().ToArray();
var directories = paths.Select(Path.GetDirectoryName).Distinct().ToArray();
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    foreach (var directory in directories)
    {
        var candidate = Path.Combine(directory!, name.Name + ".dll");
        if (File.Exists(candidate))
            return AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
    }
    return null;
};

var resolver = new DefaultJsonTypeInfoResolver();
resolver.Modifiers.Add(info =>
{
    for (var i = info.Properties.Count - 1; i >= 0; i--)
    {
        if (info.Properties[i].AttributeProvider is not PropertyInfo property ||
            property.GetMethod?.IsPublic != true || property.SetMethod?.IsPublic != true)
            info.Properties.RemoveAt(i);
    }
});
var jsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    TypeInfoResolver = resolver,
    Converters = { new JsonStringEnumConverter() }
};
var sections = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
foreach (var path in paths)
{
    var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    foreach (var type in assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract &&
                 !t.ContainsGenericParameters && t.Name.EndsWith("Options", StringComparison.Ordinal)))
    {
        var section = type.GetField("ConfigurationSectionName", BindingFlags.Public | BindingFlags.Static);
        if (section is not { IsLiteral: true, IsInitOnly: false } || section.FieldType != typeof(string))
            continue;
        var name = (string?)section.GetRawConstantValue();
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException($"Empty configuration section on {type.FullName}.");
        var parent = sections;
        var parts = name.Split(':');
        foreach (var part in parts[..^1])
        {
            parent[part] ??= new JsonObject(sections.Options);
            parent = parent[part] as JsonObject
                ?? throw new InvalidOperationException($"Conflicting configuration section: {name}");
        }
        var defaults = Activator.CreateInstance(type, nonPublic: true);
        parent.Add(parts[^1], JsonSerializer.SerializeToNode(defaults, type, jsonOptions));
    }
}

if (sections.Count == 0)
    throw new InvalidOperationException("No configuration options were found in the built assemblies.");
File.WriteAllText(args[1], sections.ToJsonString(jsonOptions) + "\n");
CSHARP

dotnet build "$temporary/Export.csproj" --configuration Release --nologo --verbosity quiet >&2
dotnet "$temporary/bin/Release/net10.0/Export.dll" "$temporary/assemblies.txt" "$temporary/appsettings.sample.json"
cp -- "$temporary/appsettings.sample.json" "$output"
printf 'Generated %s\n' "$output"
