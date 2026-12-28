/*
 * ============================================================================
 * OPENFACTOR TECHNOLOGY GROUP
 * CONFIDENTIAL AND PROPRIETARY SOFTWARE
 * ============================================================================
 * Copyright (c) 2026 OpenFactor Technology Group.
 * All rights reserved.
 * PRODUCT       : OFTSure UIP
 * COMPONENT     : StaticData.Generator
 * CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
 * This source code and its associated documentation contain confidential and
 * proprietary information belonging to OpenFactor Technology Group or its
 * applicable intellectual property rights holder.
 * This material is provided solely for authorised development, maintenance,
 * operation or evaluation purposes, as applicable. No person may reproduce,
 * modify, distribute, disclose, publish or otherwise use this material except
 * as expressly permitted by an applicable written agreement or licence.
 * No ownership rights or licence to any intellectual property are granted
 * by the inclusion of this notice, except as expressly provided in an
 * applicable written agreement or licence.
 * Third-party software, open-source components and customer-owned materials
 * remain subject to their respective ownership rights and applicable licences
 * or agreements.
 * UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
 * ============================================================================
 */
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Insys.StaticData.Generator;

// Generates the static data entities, inputs, EF mappings, descriptors and endpoints for every static data table: those
// of V0002, and those later migrations create or extend (Schema.ReadAll). Each needs an entry in the catalogue, or in
// docs/specs/static-data-catalogue-additions.json for tables added after the original specification.
// Usage: dotnet run --project tools/Insys.StaticData.Generator [-- <repository root>]
// Output is deterministic and committed. Never edit the generated files; change the generator or the inputs.
var root = args.Length > 0 ? args[0] : FindRoot();
Emit.Notice = File.ReadAllLines(Path.Combine(root, "tools", "source-header.txt"));
var tables = Schema.ReadAll(Path.Combine(root, "db", "migrations"));
using var catalogue = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "specs", "static-data-catalogue.json")));
var additionsPath = Path.Combine(root, "docs", "specs", "static-data-catalogue-additions.json");
using var additions = JsonDocument.Parse(File.Exists(additionsPath) ? File.ReadAllText(additionsPath) : """{"entities":[]}""");

var entities = new List<Entity>();
foreach (var item in catalogue.RootElement.GetProperty("entities").EnumerateArray().Concat(additions.RootElement.GetProperty("entities").EnumerateArray()))
{
    var tableName = item.GetProperty("table").GetString()!;
    if (!tables.TryGetValue(tableName, out var table))
    {
        // "tenant.tenant (core)" is the tenant register in V0001, owned by the Tenancy module's own code.
        Console.WriteLine($"skip {tableName}: not a static data table in the migrations");
        continue;
    }

    var module = Modules.BySchema[table.Schema];
    var name = item.GetProperty("entity").GetString()!;
    var catalogueFields = item.TryGetProperty("fields", out var declared)
        ? declared.EnumerateArray().ToDictionary(f => f.GetProperty("name").GetString()!, f => f.GetProperty("mandatory").GetBoolean(), StringComparer.Ordinal)
        : new Dictionary<string, bool>(StringComparer.Ordinal);
    entities.Add(new Entity(table, module, name, Names.Pascal(name), Names.Kebab(name), EntityCode(table.Name),
        item.GetProperty("scope").GetString()!, item.GetProperty("tier").GetInt32(), table.Statuses.Contains("PUBLISHED") ? "Configuration" : "Reference",
        item.GetProperty("module").GetString()!, catalogueFields));
}

// The catalogue's mandatory flag is the contract (BR-084, BR-085): every field of a table is in its catalogue entry, and a
// column the database requires is mandatory there. The generated input then requires exactly the mandatory fields.
var disagreements = entities.SelectMany(Emit.CatalogueDisagreements).ToList();
if (disagreements.Count > 0)
{
    throw new InvalidOperationException("The static data catalogue disagrees with the migrations:\n  " + string.Join("\n  ", disagreements));
}

var unmatched = tables.Keys.Except(entities.Select(e => e.Table.FullName)).ToList();
if (unmatched.Count > 0)
{
    throw new InvalidOperationException($"Tables without a catalogue entry: {string.Join(", ", unmatched)}");
}

foreach (var group in entities.GroupBy(e => e.Module.Name))
{
    var duplicates = group.GroupBy(e => e.ClassName).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
    if (duplicates.Count > 0 || group.GroupBy(e => e.Route).Any(g => g.Count() > 1))
    {
        throw new InvalidOperationException($"{group.Key}: duplicate entity names {string.Join(", ", duplicates)}");
    }

    var infrastructure = Path.Combine(root, "src", "Modules", group.Key, $"Insys.{group.Key}.Infrastructure", "StaticData", "Generated");
    var api = Path.Combine(root, "src", "Modules", group.Key, $"Insys.{group.Key}.Api", "StaticData", "Generated");
    var ordered = group.OrderBy(e => e.Table.FullName, StringComparer.Ordinal).ToList();
    var files = ordered.ToDictionary(e => Path.Combine(infrastructure, $"{e.ClassName}.g.cs"), Emit.Entity);
    files[Path.Combine(infrastructure, $"{group.Key}StaticData.g.cs")] = Emit.Model(group.Key, ordered);
    files[Path.Combine(api, $"{group.Key}StaticDataEndpoints.g.cs")] = Emit.Endpoints(group.Key, ordered);
    Sync(infrastructure, files);
    Sync(api, files);
    Console.WriteLine($"{group.Key}: {ordered.Count} tables");
}

// AIA-086, OQ-178: which tables each table refers to, from the catalogue's Ref fields and docs/specs/static-data-references.json, so a SETUP change set
// applies a table after those it refers to. Every Ref type must be in the map (null when it isn't static data), so a new one can't go unordered.
using (var map = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "specs", "static-data-references.json"))))
{
    var types = map.RootElement.GetProperty("types").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.GetString(), StringComparer.Ordinal);
    var overrides = map.RootElement.GetProperty("fields").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? null : p.Value.GetString(), StringComparer.Ordinal);
    var known = entities.Select(e => e.Table.FullName).ToHashSet(StringComparer.Ordinal);
    var references = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    var unmapped = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var item in catalogue.RootElement.GetProperty("entities").EnumerateArray().Concat(additions.RootElement.GetProperty("entities").EnumerateArray()))
    {
        var table = item.GetProperty("table").GetString()!;
        if (!known.Contains(table) || !item.TryGetProperty("fields", out var fields))
        {
            continue;
        }

        foreach (var field in fields.EnumerateArray())
        {
            if (!field.TryGetProperty("logicalType", out var logical) || RefType(logical.GetString() ?? "") is not { } type)
            {
                continue;
            }

            var key = $"{table}.{field.GetProperty("name").GetString()}";
            if (!overrides.TryGetValue(key, out var target) && !types.TryGetValue(type, out target))
            {
                unmapped.Add($"{type} ({key})");
                continue;
            }

            if (target is not null && target != table && known.Contains(target))
            {
                (references.TryGetValue(table, out var set) ? set : references[table] = new SortedSet<string>(StringComparer.Ordinal)).Add(target);
            }
        }
    }

    if (unmapped.Count > 0)
    {
        throw new InvalidOperationException("Reference types missing from docs/specs/static-data-references.json:\n  " + string.Join("\n  ", unmapped));
    }

    var generated = Path.Combine(root, "src", "BuildingBlocks", "Insys.BuildingBlocks.Application", "Generated");
    Sync(generated, new Dictionary<string, string>
    {
        [Path.Combine(generated, "StaticDataReferences.g.cs")] = Emit.References(references),
        [Path.Combine(generated, "StaticDataFields.g.cs")] = Emit.FieldNames(entities),
    });
    Console.WriteLine($"References: {references.Count} tables refer to others.");
}

Console.WriteLine($"Generated {entities.Count} static data tables.");
return 0;

// "Ref Account", "List<Ref Role>", "Ref Channel (empty = all)", "Ref Notification type[]": the type named.
static string? RefType(string logical)
{
    var match = System.Text.RegularExpressions.Regex.Match(logical.Replace("List<", "", StringComparison.Ordinal).TrimEnd('>'), @"^Ref ([A-Za-z /]+?)(\[\])?(\s*\(.*\))?$");
    return match.Success ? match.Groups[1].Value.Trim() : null;
}

static string EntityCode(string table) =>
    table.Length <= 40 ? table : $"{table[..31]}_{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(table)))[..8]}";

// Writes only files whose content changed and deletes only files no longer generated, so a synced folder (for
// example iCloud Drive) does not see whole directories replaced.
static void Sync(string directory, Dictionary<string, string> files)
{
    Directory.CreateDirectory(directory);
    foreach (var (path, content) in files.Where(f => Path.GetDirectoryName(f.Key) == directory))
    {
        var normalised = content.ReplaceLineEndings("\n");
        if (!File.Exists(path) || File.ReadAllText(path) != normalised)
        {
            File.WriteAllText(path, normalised, new UTF8Encoding(false));
        }
    }

    foreach (var stale in Directory.GetFiles(directory).Where(f => !files.ContainsKey(f)))
    {
        File.Delete(stale);
    }
}

static string FindRoot()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, "Insys.slnx")))
        {
            return directory.FullName;
        }
    }

    throw new InvalidOperationException("Run from inside the repository, or pass its root.");
}

internal sealed record Entity(Table Table, ModuleInfo Module, string Name, string ClassName, string Route, string EntityCode, string Scope, int Tier, string Lifecycle,
    string CatalogueModule, IReadOnlyDictionary<string, bool> CatalogueFields);

internal static class Names
{
    public static string Pascal(string text)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Append(c);
            }
            else if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            words.Add(current.ToString());
        }

        var result = string.Concat(words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        return char.IsDigit(result[0]) ? "N" + result : result;
    }

    public static string Camel(string pascal) => char.ToLowerInvariant(pascal[0]) + pascal[1..];

    public static string Kebab(string text)
    {
        var builder = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return builder.ToString().Trim('-');
    }

    public static string Literal(string value) => "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}

internal sealed record Field(Column Column, string Property, string EntityType, string InputType, string Apply, List<string> Config, List<string> Checks, bool JsonIgnore);

internal static class Emit
{
    /// <summary>How a duration (an interval column) is read and written, for the OpenAPI documents.</summary>
    private const string DurationDescription = "An ISO 8601 duration, such as P7Y, P18M or P30D.";

    /// <summary>The OpenFactor source file header (tools/source-header.txt), set before any file is emitted.</summary>
    public static string[] Notice { get; set; } = [];

    /// <summary>The source file header for the owning module, then the auto-generated marker.</summary>
    private static string Header(string module) =>
        "/*\n" + string.Concat(Notice.Select(line => $" * {line.Replace("{COMPONENT}", module, StringComparison.Ordinal)}\n")) + " */\n" + Marker;

    private const string Marker = """
        // <auto-generated>
        // Generated by tools/Insys.StaticData.Generator from db/migrations/V0002__static_data_schema.sql and
        // docs/specs/static-data-catalogue.json. Do not edit; run the generator instead.
        // </auto-generated>
        #nullable enable

        """;

    /// <summary>The tables each static data table refers to (AIA-086, OQ-178), for the order a SETUP change set is applied in.</summary>
    public static string References(SortedDictionary<string, SortedSet<string>> references)
    {
        var s = new StringBuilder(Header("BuildingBlocks.Application"));
        s.AppendLine("namespace Insys.BuildingBlocks.Application;");
        s.AppendLine();
        s.AppendLine("/// <summary>");
        s.AppendLine("/// The static data tables each table refers to, from the catalogue's Ref fields (docs/specs/static-data-references.json maps each type to its table). A");
        s.AppendLine("/// table's own rows referring to each other aren't listed: one batch is one transaction.");
        s.AppendLine("/// </summary>");
        s.AppendLine("public static class StaticDataReferences");
        s.AppendLine("{");
        s.AppendLine("    public static readonly IReadOnlyDictionary<string, string[]> Refers = new Dictionary<string, string[]>(StringComparer.Ordinal)");
        s.AppendLine("    {");
        foreach (var (table, targets) in references)
        {
            s.AppendLine($"        [\"{table}\"] = [{string.Join(", ", targets.Select(t => $"\"{t}\""))}],");
        }

        s.AppendLine("    };");
        s.AppendLine("}");
        return s.ToString();
    }

    /// <summary>Each table's fields as its API takes them (AIA-012): AI-1's field list is generated from these, never written by hand.</summary>
    public static string FieldNames(IEnumerable<Entity> entities)
    {
        var s = new StringBuilder(Header("BuildingBlocks.Application"));
        s.AppendLine("namespace Insys.BuildingBlocks.Application;");
        s.AppendLine();
        s.AppendLine("/// <summary>Each static data table's fields, by the names its API takes (a row's code aside), from the V0002 DDL and the catalogue.</summary>");
        s.AppendLine("public static class StaticDataFields");
        s.AppendLine("{");
        s.AppendLine("    public static readonly IReadOnlyDictionary<string, string[]> Of = new Dictionary<string, string[]>(StringComparer.Ordinal)");
        s.AppendLine("    {");
        foreach (var entity in entities.OrderBy(e => e.Table.FullName, StringComparer.Ordinal))
        {
            var names = Fields(entity).Select(f => Names.Camel(f.Property)).Where(n => n != "code");
            s.AppendLine($"        [\"{entity.Table.FullName}\"] = [{string.Join(", ", names.Select(n => $"\"{n}\""))}],");
        }

        s.AppendLine("    };");
        s.AppendLine("}");
        return s.ToString();
    }

    public static string Entity(Entity entity)
    {
        var fields = Fields(entity);
        var ns = $"Insys.{entity.Module.Name}.Infrastructure.StaticData";
        var s = new StringBuilder(Header(entity.Module.Name));
        s.AppendLine("using System.Text.Json;");
        s.AppendLine("using System.Text.Json.Serialization;");
        s.AppendLine("using Insys.BuildingBlocks.Application.Security;");
        s.AppendLine("using Insys.BuildingBlocks.Infrastructure.StaticData;");
        s.AppendLine();
        s.AppendLine($"namespace {ns};");
        s.AppendLine();
        s.AppendLine($"/// <summary>{Xml(entity.Name)}: {entity.Table.FullName}. Scope {entity.Scope}, Tier {entity.Tier}, {entity.Lifecycle.ToLowerInvariant()} lifecycle.</summary>");
        s.AppendLine($"public sealed class {entity.ClassName} : StaticRecord<{entity.ClassName}Input>");
        s.AppendLine("{");
        foreach (var field in fields)
        {
            if (field.JsonIgnore)
            {
                s.AppendLine("    [JsonIgnore]");
            }

            var initializer = field.EntityType switch
            {
                "string" => " = \"\";",
                "string[]" or "bool[]" => " = [];",
                "byte[]" => " = [];",
                _ => "",
            };
            if (field.Column.AllowedValues is { } entityValues)
            {
                s.AppendLine($"    [Insys.BuildingBlocks.Domain.OneOf({string.Join(", ", entityValues.Select(Names.Literal))})]");
            }

            if (field.Column.SqlType == "interval")
            {
                s.AppendLine($"    [System.ComponentModel.Description({Names.Literal(DurationDescription)})]");
            }

            s.AppendLine($"    public {field.EntityType} {field.Property} {{ get; set; }}{initializer}");
            s.AppendLine();
        }

        s.AppendLine($"    public override void ApplyFields({entity.ClassName}Input input, IFieldProtector protector)");
        s.AppendLine("    {");
        foreach (var line in fields.Select(f => f.Apply).Where(a => a.Length > 0).Distinct())
        {
            s.AppendLine($"        {line}");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        s.AppendLine();
        s.AppendLine($"/// <summary>The fields a client sends for {Xml(entity.Name)}.</summary>");
        s.AppendLine($"public sealed record {entity.ClassName}Input : StaticRecordInput");
        s.AppendLine("{");
        foreach (var field in fields.Where(f => f.InputType.Length > 0))
        {
            if (field.Column.AllowedValues is { } inputValues)
            {
                s.AppendLine($"    [Insys.BuildingBlocks.Domain.OneOf({string.Join(", ", inputValues.Select(Names.Literal))})]");
            }

            if (field.Column.SqlType == "interval")
            {
                s.AppendLine($"    [System.ComponentModel.Description({Names.Literal(DurationDescription)})]");
            }

            if (field.Checks.Any(c => c.StartsWith("errors.Required(", StringComparison.Ordinal)))
            {
                s.AppendLine("    [Insys.BuildingBlocks.Domain.RequiredField]");
            }

            s.AppendLine($"    public {field.InputType} {InputName(field)} {{ get; init; }}");
            s.AppendLine();
        }

        s.AppendLine("    protected override void ValidateFields(StaticFieldErrors errors)");
        s.AppendLine("    {");
        foreach (var check in fields.SelectMany(f => f.Checks))
        {
            s.AppendLine($"        {check}");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    public static string Model(string module, List<Entity> entities)
    {
        var s = new StringBuilder(Header(module));
        s.AppendLine("using Insys.BuildingBlocks.Infrastructure.StaticData;");
        s.AppendLine("using Microsoft.EntityFrameworkCore;");
        s.AppendLine();
        s.AppendLine($"namespace Insys.{module}.Infrastructure.StaticData;");
        s.AppendLine();
        s.AppendLine($"/// <summary>The {entities.Count} static data tables owned by the {module} module.</summary>");
        s.AppendLine($"public static class {module}StaticData");
        s.AppendLine("{");
        s.AppendLine("    public static readonly IReadOnlyList<StaticDataDescriptor> Descriptors =");
        s.AppendLine("    [");
        foreach (var e in entities)
        {
            s.AppendLine($"        new({Names.Literal(e.Table.Schema)}, {Names.Literal(e.Table.Name)}, {Names.Literal(e.EntityCode)}, {Names.Literal(e.Name)}, "
                + $"{Names.Literal(e.Module.Route)}, {Names.Literal(e.Route)}, StaticScope.{e.Scope}, {e.Tier}, StaticLifecycle.{e.Lifecycle}, "
                + $"typeof({e.ClassName}), typeof({e.ClassName}Input), {Names.Literal(e.CatalogueModule)}),");
        }

        s.AppendLine("    ];");
        s.AppendLine();
        s.AppendLine("    public static void Configure(ModelBuilder modelBuilder)");
        s.AppendLine("    {");
        foreach (var e in entities)
        {
            s.AppendLine($"        modelBuilder.Entity<{e.ClassName}>(entity =>");
            s.AppendLine("        {");
            s.AppendLine($"            entity.ToTable({Names.Literal(e.Table.Name)}, {Names.Literal(e.Table.Schema)});");
            s.AppendLine("            StaticModel.ConfigureCommon(entity);");
            foreach (var field in Fields(e))
            {
                s.AppendLine($"            entity.Property(x => x.{field.Property}).HasColumnName({Names.Literal(field.Column.Name)}){string.Concat(field.Config)};");
            }

            s.AppendLine("        });");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    public static string Endpoints(string module, List<Entity> entities)
    {
        var s = new StringBuilder(Header(module));
        s.AppendLine("using Insys.BuildingBlocks.Api.StaticData;");
        s.AppendLine($"using Insys.{module}.Infrastructure.Persistence;");
        s.AppendLine($"using Insys.{module}.Infrastructure.StaticData;");
        s.AppendLine("using Microsoft.AspNetCore.Routing;");
        s.AppendLine();
        s.AppendLine($"namespace Insys.{module}.Api.StaticData;");
        s.AppendLine();
        s.AppendLine($"public static class {module}StaticDataEndpoints");
        s.AppendLine("{");
        s.AppendLine($"    public const string Tag = \"{module} static data\";");
        s.AppendLine();
        s.AppendLine("    public static void MapStaticData(IEndpointRouteBuilder api)");
        s.AppendLine("    {");
        for (var i = 0; i < entities.Count; i++)
        {
            // Tables whose rows an aggregate manages (its own lifecycle and approval) get the read endpoints only.
            var readOnly = AggregateManagedTables.Contains(entities[i].Table.FullName) ? ", readOnly: true" : "";
            s.AppendLine($"        api.MapStaticEntity<{module}DbContext, {entities[i].ClassName}, {entities[i].ClassName}Input>({module}StaticData.Descriptors[{i}], Tag{readOnly});");
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        return s.ToString();
    }

    /// <summary>Static tables that are an aggregate's state: ProductVersion manages product versions (domain-model.json, PRD-002 to PRD-007).</summary>
    private static readonly HashSet<string> AggregateManagedTables = ["product.cfg_product_definitions_and_versions"];

    /// <summary>Columns V0012 made nullable and deprecated (ADR-010): record_status, or an aggregate, holds the state instead.</summary>
    private static readonly HashSet<string> DeprecatedColumns =
    [
        "product.cfg_product_definitions_and_versions.status",
        "integration.cfg_api_catalogue_entries.status",
        "integration.cfg_event_schema_versions.status",
        "finance.cfg_accounting_calendar_and_periods.status",
    ];

    private static string InputName(Field field) => field.Column.Name.EndsWith("_enc", StringComparison.Ordinal)
        ? Names.Pascal(field.Column.Name[..^4])
        : field.Property;

    /// <summary>Catalogue field names the migrations store under another column name (reserved words, V0002's header).</summary>
    private static readonly Dictionary<string, string> RenamedFields = new(StringComparer.Ordinal)
    {
        ["end"] = "end_date", ["limit"] = "limit_value", ["window"] = "window_duration", ["start"] = "start_date",
    };

    /// <summary>The column a catalogue field is stored in: renamed, or encrypted as name_enc (DBA-014).</summary>
    private static string ColumnOf(Table table, string field)
    {
        var name = RenamedFields.GetValueOrDefault(field, field);
        return table.Columns.Any(c => c.Name == name + "_enc") ? name + "_enc" : name;
    }

    /// <summary>The table's own columns a client sends: not common, not deprecated, and not a masked field's hash or last four.</summary>
    private static IEnumerable<Column> OwnColumns(Entity entity) => entity.Table.Columns.Where(c => !Schema.CommonColumns.Contains(c.Name)
        && !DeprecatedColumns.Contains($"{entity.Table.FullName}.{c.Name}")
        && !entity.Table.Columns.Any(e => e.Name.EndsWith("_enc", StringComparison.Ordinal) && (c.Name == e.Name[..^4] + "_hash" || c.Name == e.Name[..^4] + "_last4")));

    private static bool Mandatory(Entity entity, string column) =>
        entity.CatalogueFields.Any(f => f.Value && ColumnOf(entity.Table, f.Key) == column);

    /// <summary>Where the catalogue entry and the table disagree: a field with no column, a column with no field, or a column the database requires that the catalogue calls optional.</summary>
    public static IEnumerable<string> CatalogueDisagreements(Entity entity)
    {
        var table = entity.Table.FullName;
        var columns = entity.Table.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var field in entity.CatalogueFields.Keys.Where(f => !Schema.CommonColumns.Contains(f) && !columns.Contains(ColumnOf(entity.Table, f))))
        {
            yield return $"{table}: the catalogue's field {field} has no column";
        }

        foreach (var column in OwnColumns(entity))
        {
            var declared = entity.CatalogueFields.Where(f => ColumnOf(entity.Table, f.Key) == column.Name).ToList();
            if (declared.Count == 0)
            {
                yield return $"{table}.{column.Name}: not in the catalogue entry's fields";
            }
            else if (column.NotNull && !declared.Any(f => f.Value))
            {
                yield return $"{table}.{column.Name}: NOT NULL, but the catalogue marks it optional";
            }
        }
    }

    private static List<Field> Fields(Entity entity)
    {
        var fields = new List<Field>();
        var columns = entity.Table.Columns.Where(c => !Schema.CommonColumns.Contains(c.Name) && !DeprecatedColumns.Contains($"{entity.Table.FullName}.{c.Name}")).ToList();
        foreach (var column in columns)
        {
            var property = Names.Pascal(column.Name);
            if (property == entity.ClassName)
            {
                property += "Value";
            }

            var json = Names.Camel(property);
            var notNull = column.NotNull;
            var required = notNull || Mandatory(entity, column.Name);
            var config = new List<string>();
            var checks = new List<string>();
            string entityType, inputType, apply;
            var ignore = false;

            if (column.Name.EndsWith("_enc", StringComparison.Ordinal))
            {
                // A masked field (DBA-014): the client sends plain text; _enc, _hash and _last4 are derived and only _last4 is returned.
                var baseName = column.Name[..^4];
                var plain = Names.Pascal(baseName);
                var hasLast4 = columns.Any(c => c.Name == baseName + "_last4");
                entityType = notNull ? "byte[]" : "byte[]?";
                inputType = "string?";
                apply = notNull
                    ? $"var {Names.Camel(plain)} = protector.Protect(input.{plain}!); {property} = {Names.Camel(plain)}.Encrypted; {plain}Hash = {Names.Camel(plain)}.Hash;"
                      + (hasLast4 ? $" {plain}Last4 = {Names.Camel(plain)}.Last4;" : "")
                    : $"var {Names.Camel(plain)} = input.{plain} is null ? null : protector.Protect(input.{plain}); {property} = {Names.Camel(plain)}?.Encrypted; {plain}Hash = {Names.Camel(plain)}?.Hash;"
                      + (hasLast4 ? $" {plain}Last4 = {Names.Camel(plain)}?.Last4;" : "");
                ignore = true;
                if (required)
                {
                    checks.Add($"errors.Required(\"{Names.Camel(plain)}\", {plain});");
                }

                fields.Add(new Field(column, property, entityType, inputType, apply, config, checks, ignore));
                continue;
            }

            if (columns.Any(c => c.Name.EndsWith("_enc", StringComparison.Ordinal)
                    && (column.Name == c.Name[..^4] + "_hash" || column.Name == c.Name[..^4] + "_last4")))
            {
                var maskedType = column.MaxLength is { } n ? $".HasMaxLength({n})" : "";
                fields.Add(new Field(column, property, notNull ? "string" : "string?", "", "", [maskedType], [], column.Name.EndsWith("_hash", StringComparison.Ordinal)));
                continue;
            }

            var sql = column.SqlType;
            (entityType, inputType) = sql switch
            {
                _ when sql.StartsWith("varchar", StringComparison.Ordinal) || sql.StartsWith("char(", StringComparison.Ordinal) || sql == "text" => ("string", "string?"),
                "uuid" => ("Guid", "Guid?"),
                "integer" => ("int", "int?"),
                "bigint" => ("long", "long?"),
                "smallint" => ("short", "short?"),
                _ when sql.StartsWith("numeric", StringComparison.Ordinal) => ("decimal", "decimal?"),
                "boolean" => ("bool", "bool?"),
                "date" => ("DateOnly", "DateOnly?"),
                "timestamptz" => ("DateTimeOffset", "DateTimeOffset?"),
                "jsonb" => ("JsonElement", "JsonElement?"),
                "text[]" => ("string[]", "string[]?"),
                "boolean[]" => ("bool[]", "bool[]?"),
                "integer[]" => ("int[]", "int[]?"),
                "interval" => ("string", "string?"),
                "int4range" => ("string", "string?"),
                "numrange" => ("string", "string?"),
                "cidr[]" => ("string[]", "string[]?"),
                _ => throw new InvalidOperationException($"{entity.Table.FullName}.{column.Name}: unmapped type {sql}"),
            };

            var valueType = entityType is "Guid" or "int" or "long" or "short" or "decimal" or "bool" or "DateOnly" or "DateTimeOffset" or "JsonElement";
            if (!notNull)
            {
                entityType += "?";
            }

            apply = notNull
                ? $"{property} = input.{property}{(valueType ? ".GetValueOrDefault()" : "!")};"
                : $"{property} = input.{property};";

            if (column.MaxLength is { } max)
            {
                config.Add($".HasMaxLength({max})");
                checks.Add($"errors.MaxLength(\"{json}\", {property}, {max});");
            }

            if (sql.StartsWith("numeric(", StringComparison.Ordinal))
            {
                var parts = sql[8..^1].Split(',').Select(p => p.Trim()).ToArray();
                config.Add(parts.Length == 2 ? $".HasPrecision({parts[0]}, {parts[1]})" : $".HasPrecision({parts[0]})");
            }

            switch (sql)
            {
                case "jsonb":
                    config.Add(".HasColumnType(\"jsonb\")");
                    break;
                case "interval":
                    config.Add($".HasConversion(StaticConverters.{(notNull ? "" : "Optional")}Duration).HasColumnType(\"interval\")");
                    checks.Add($"errors.Valid(\"{json}\", {property}, StaticConverters.IsDuration, \"an ISO 8601 duration such as P3M\");");
                    break;
                case "int4range":
                    config.Add($".HasConversion(StaticConverters.{(notNull ? "" : "Optional")}IntRange).HasColumnType(\"int4range\")");
                    checks.Add($"errors.Valid(\"{json}\", {property}, StaticConverters.IsIntRange, \"a range such as [18,30)\");");
                    break;
                case "numrange":
                    config.Add($".HasConversion(StaticConverters.{(notNull ? "" : "Optional")}DecimalRange).HasColumnType(\"numrange\")");
                    checks.Add($"errors.Valid(\"{json}\", {property}, StaticConverters.IsDecimalRange, \"a range such as [0,1000.50)\");");
                    break;
                case "cidr[]":
                    config.Add($".HasConversion(StaticConverters.{(notNull ? "" : "Optional")}CidrArray).HasColumnType(\"cidr[]\")");
                    checks.Add($"if ({property} is not null) {{ foreach (var item in {property}) {{ errors.Valid(\"{json}\", item, StaticConverters.IsCidr, \"CIDR notation such as 10.0.0.0/8\"); }} }}");
                    break;
            }

            if (required)
            {
                checks.Insert(0, $"errors.Required(\"{json}\", {property});");
            }

            if (column.AllowedValues is { } allowed)
            {
                var list = "[" + string.Join(", ", allowed.Select(Names.Literal)) + "]";
                checks.Add(column.ArrayValues ? $"errors.AllOneOf(\"{json}\", {property}, {list});" : $"errors.OneOf(\"{json}\", {property}, {list});");
            }

            if (column.Between is { } between)
            {
                checks.Add($"if ({property} is < {between.Min} or > {between.Max}) {{ errors.Add(\"{json}\", \"{json} must be between {between.Min} and {between.Max}.\"); }}");
            }

            if (column.Pattern is { } pattern)
            {
                checks.Add($"errors.Valid(\"{json}\", {property}, v => System.Text.RegularExpressions.Regex.IsMatch(v, {Verbatim(pattern)}), \"in the format {Escape(pattern)}\");");
            }

            fields.Add(new Field(column, property, entityType, inputType, apply, config, checks, ignore));
        }

        return fields;
    }

    private static string Verbatim(string value) => "@\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string Xml(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
