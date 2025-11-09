using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

namespace SharpQLite.SourceGenerator
{
    [Generator]
    public class SharpQLiteSourceGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            // Generate API wrapper methods based on SQLite function definitions
            var apiDeclarations = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: static (s, _) => IsSQLiteApiDeclaration(s),
                    transform: static (ctx, _) => GetApiDeclaration(ctx))
                .Where(static m => m is not null)
                .Collect();

            // Generate native library binding code
            var nativeBindingDeclarations = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: static (s, _) => IsNativeBindingDeclaration(s),
                    transform: static (ctx, _) => GetNativeBindingDeclaration(ctx))
                .Where(static m => m is not null)
                .Collect();

            // Generate error code mappings
            var errorCodeDeclarations = context.SyntaxProvider
                .CreateSyntaxProvider(
                    predicate: static (s, _) => IsErrorCodeDeclaration(s),
                    transform: static (ctx, _) => GetErrorCodeDeclaration(ctx))
                .Where(static m => m is not null)
                .Collect();

            // Combine all sources and generate code
            context.RegisterSourceOutput(apiDeclarations, GenerateApiWrappers);
            context.RegisterSourceOutput(nativeBindingDeclarations, GenerateNativeBindings);
            context.RegisterSourceOutput(errorCodeDeclarations, GenerateErrorCodeMappings);

            // Generate version and build information
            context.RegisterPostInitializationOutput(ctx => GenerateBuildInfo(ctx));
        }

        private static bool IsSQLiteApiDeclaration(SyntaxNode node)
        {
            return node is MethodDeclarationSyntax method &&
                   method.AttributeLists.Any(attrs =>
                       attrs.Attributes.Any(attr =>
                           attr.Name.ToString().Contains("SQLiteApi") ||
                           attr.Name.ToString().Contains("DllExport")));
        }

        private static ApiDeclaration? GetApiDeclaration(GeneratorSyntaxContext context)
        {
            var method = (MethodDeclarationSyntax)context.Node;
            var methodName = method.Identifier.ValueText;
            var parameters = method.ParameterList.Parameters
                .Select(p => new ParameterInfo(
                    p.Type?.ToString() ?? "object",
                    p.Identifier.ValueText,
                    p.Default?.Value?.ToString()))
                .ToArray();

            var returnType = method.ReturnType?.ToString() ?? "void";
            var attributes = method.AttributeLists
                .SelectMany(al => al.Attributes)
                .Select(a => a.Name.ToString())
                .ToArray();

            return new ApiDeclaration(methodName, returnType, parameters, attributes);
        }

        private static bool IsNativeBindingDeclaration(SyntaxNode node)
        {
            return node is StructDeclarationSyntax @struct &&
                   @struct.Identifier.ValueText.Contains("Native") &&
                   @struct.AttributeLists.Any(attrs =>
                       attrs.Attributes.Any(attr =>
                           attr.Name.ToString().Contains("StructLayout")));
        }

        private static NativeBindingDeclaration? GetNativeBindingDeclaration(GeneratorSyntaxContext context)
        {
            var @struct = (StructDeclarationSyntax)context.Node;
            var structName = @struct.Identifier.ValueText;
            var fields = @struct.Members.OfType<FieldDeclarationSyntax>()
                .Select(f => new FieldInfo(
                    f.Declaration.Type?.ToString() ?? "object",
                    f.Declaration.Variables.First().Identifier.ValueText))
                .ToArray();

            return new NativeBindingDeclaration(structName, fields);
        }

        private static bool IsErrorCodeDeclaration(SyntaxNode node)
        {
            return node is EnumDeclarationSyntax @enum &&
                   (@enum.Identifier.ValueText.Contains("Result") ||
                    @enum.Identifier.ValueText.Contains("Error"));
        }

        private static ErrorCodeDeclaration? GetErrorCodeDeclaration(GeneratorSyntaxContext context)
        {
            var @enum = (EnumDeclarationSyntax)context.Node;
            var enumName = @enum.Identifier.ValueText;
            var members = @enum.Members
                .Select(m => new EnumMemberInfo(
                    m.Identifier.ValueText,
                    m.EqualsValue?.Value?.ToString()))
                .ToArray();

            return new ErrorCodeDeclaration(enumName, members);
        }

        private static void GenerateApiWrappers(SourceProductionContext context, ImmutableArray<ApiDeclaration?> declarations)
        {
            if (declarations.IsDefaultOrEmpty)
                return;

            var nonNullDeclarations = declarations.Where(d => d is not null).ToArray();
            if (nonNullDeclarations.Length == 0)
                return;

            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated/>");
            builder.AppendLine("using System;");
            builder.AppendLine("using System.Runtime.InteropServices;");
            builder.AppendLine("using System.ComponentModel;");
            builder.AppendLine();
            builder.AppendLine("namespace SharpQLite.Generated");
            builder.AppendLine("{");

            foreach (var declaration in nonNullDeclarations)
            {
                GenerateSingleApiWrapper(builder, declaration!);
            }

            builder.AppendLine("}");

            var sourceText = SourceText.From(builder.ToString(), Encoding.UTF8);
            context.AddSource("GeneratedApiWrappers.g.cs", sourceText);
        }

        private static void GenerateSingleApiWrapper(StringBuilder builder, ApiDeclaration declaration)
        {
            var methodName = declaration.Name;
            var parameterNames = declaration.Parameters.Select(p => p.Name).ToArray();
            var parameterList = string.Join(", ", parameterNames);
            var parameterTypes = string.Join(", ", declaration.Parameters.Select(p => $"{p.Type} {p.Name}"));

            // Generate safe wrapper method
            builder.AppendLine($"    /// <summary>");
            builder.AppendLine($"    /// Safe wrapper for SQLite API method: {methodName}");
            builder.AppendLine($"    /// </summary>");
            builder.AppendLine($"    public static {declaration.ReturnType} {methodName}Safe({parameterTypes})");
            builder.AppendLine("    {");

            if (declaration.ReturnType != "void")
            {
                builder.AppendLine($"        var result = {methodName}({parameterList});");
                builder.AppendLine("        if (IsErrorCode(result))");
                builder.AppendLine("        {");
                builder.AppendLine("            ThrowExceptionForResult(result);");
                builder.AppendLine("        }");
                builder.AppendLine("        return result;");
            }
            else
            {
                builder.AppendLine($"        {methodName}({parameterList});");
            }

            builder.AppendLine("    }");
            builder.AppendLine();

            // Generate async wrapper if applicable
            if (declaration.Parameters.Any(p => p.Type.Contains("Callback") || p.Type.Contains("Delegate")))
            {
                builder.AppendLine($"    /// <summary>");
                builder.AppendLine($"    /// Async wrapper for SQLite API method: {methodName}");
                builder.AppendLine($"    /// </summary>");
                builder.AppendLine($"    public static async Task<{declaration.ReturnType}> {methodName}Async({parameterTypes})");
                builder.AppendLine("    {");
                builder.AppendLine("        return await Task.Run(() =>");
                builder.AppendLine("        {");
                builder.AppendLine($"            return {methodName}Safe({parameterList});");
                builder.AppendLine("        });");
                builder.AppendLine("    }");
                builder.AppendLine();
            }
        }

        private static void GenerateNativeBindings(SourceProductionContext context, ImmutableArray<NativeBindingDeclaration?> declarations)
        {
            if (declarations.IsDefaultOrEmpty)
                return;

            var nonNullDeclarations = declarations.Where(d => d is not null).ToArray();
            if (nonNullDeclarations.Length == 0)
                return;

            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated/>");
            builder.AppendLine("using System;");
            builder.AppendLine("using System.Runtime.InteropServices;");
            builder.AppendLine();
            builder.AppendLine("namespace SharpQLite.Generated");
            builder.AppendLine("{");

            foreach (var declaration in nonNullDeclarations)
            {
                GenerateSingleNativeBinding(builder, declaration!);
            }

            builder.AppendLine("}");

            var sourceText = SourceText.From(builder.ToString(), Encoding.UTF8);
            context.AddSource("GeneratedNativeBindings.g.cs", sourceText);
        }

        private static void GenerateSingleNativeBinding(StringBuilder builder, NativeBindingDeclaration declaration)
        {
            builder.AppendLine($"    [StructLayout(LayoutKind.Sequential)]");
            builder.AppendLine($"    public struct {declaration.Name}");
            builder.AppendLine("    {");

            foreach (var field in declaration.Fields)
            {
                builder.AppendLine($"        public {field.Type} {field.Name};");
            }

            builder.AppendLine("    }");
            builder.AppendLine();
        }

        private static void GenerateErrorCodeMappings(SourceProductionContext context, ImmutableArray<ErrorCodeDeclaration?> declarations)
        {
            if (declarations.IsDefaultOrEmpty)
                return;

            var nonNullDeclarations = declarations.Where(d => d is not null).ToArray();
            if (nonNullDeclarations.Length == 0)
                return;

            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated/>");
            builder.AppendLine("using System;");
            builder.AppendLine("using System.Collections.Generic;");
            builder.AppendLine();
            builder.AppendLine("namespace SharpQLite.Generated");
            builder.AppendLine("{");
            builder.AppendLine("    public static class ErrorCodeMapper");
            builder.AppendLine("    {");

            foreach (var declaration in nonNullDeclarations)
            {
                GenerateSingleErrorCodeMapping(builder, declaration!);
            }

            builder.AppendLine("        public static bool IsErrorCode(int code)");
            builder.AppendLine("        {");
            builder.AppendLine("            return ErrorDescriptions.ContainsKey(code);");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        public static void ThrowExceptionForResult(int code)");
            builder.AppendLine("        {");
            builder.AppendLine("            if (ErrorDescriptions.TryGetValue(code, out var description))");
            builder.AppendLine("            {");
            builder.AppendLine("                throw new SQLiteException(description, code);");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
            builder.AppendLine();
            builder.AppendLine("        private static readonly Dictionary<int, string> ErrorDescriptions = new()");
            builder.AppendLine("        {");

            var allMembers = nonNullDeclarations.SelectMany(d => d!.Members);
            foreach (var member in allMembers)
            {
                if (int.TryParse(member.Value, out var code))
                {
                    builder.AppendLine($"            {{ {code}, \"{member.Name}\" }},");
                }
            }

            builder.AppendLine("        };");
            builder.AppendLine("    }");
            builder.AppendLine("}");

            var sourceText = SourceText.From(builder.ToString(), Encoding.UTF8);
            context.AddSource("GeneratedErrorCodeMappings.g.cs", sourceText);
        }

        private static void GenerateSingleErrorCodeMapping(StringBuilder builder, ErrorCodeDeclaration declaration)
        {
            // Additional error code mappings can be added here if needed
        }

        private static void GenerateBuildInfo(IncrementalGeneratorPostInitializationContext context)
        {
            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated/>");
            builder.AppendLine("using System;");
            builder.AppendLine("using System.Reflection;");
            builder.AppendLine();
            builder.AppendLine("namespace SharpQLite.Generated");
            builder.AppendLine("{");
            builder.AppendLine("    public static class BuildInfo");
            builder.AppendLine("    {");
            builder.AppendLine("        public static readonly string Version = typeof(BuildInfo).Assembly");
            builder.AppendLine("            .GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? \"Unknown\";");
            builder.AppendLine("        ");
            builder.AppendLine("        public static readonly string BuildTimestamp = typeof(BuildInfo).Assembly");
            builder.AppendLine("            .GetCustomAttribute<AssemblyMetadataAttribute>()?.Value ?? \"Unknown\";");
            builder.AppendLine("        ");
            builder.AppendLine("        public static readonly string GitCommit = typeof(BuildInfo).Assembly");
            builder.AppendLine("            .GetCustomAttribute<AssemblyMetadataAttribute>()?.Key == \"GitCommit\"");
            builder.AppendLine("            ? typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyMetadataAttribute>()?.Value ?? \"Unknown\"");
            builder.AppendLine("            : \"Unknown\";");
            builder.AppendLine("    }");
            builder.AppendLine("}");

            var sourceText = SourceText.From(builder.ToString(), Encoding.UTF8);
            context.AddSource("BuildInfo.g.cs", sourceText);
        }
    }

    // Helper classes for storing declaration information
    internal class ApiDeclaration
    {
        public string Name { get; }
        public string ReturnType { get; }
        public ParameterInfo[] Parameters { get; }
        public string[] Attributes { get; }

        public ApiDeclaration(string name, string returnType, ParameterInfo[] parameters, string[] attributes)
        {
            Name = name;
            ReturnType = returnType;
            Parameters = parameters;
            Attributes = attributes;
        }
    }

    internal class ParameterInfo
    {
        public string Type { get; }
        public string Name { get; }
        public string? DefaultValue { get; }

        public ParameterInfo(string type, string name, string? defaultValue = null)
        {
            Type = type;
            Name = name;
            DefaultValue = defaultValue;
        }
    }

    internal class NativeBindingDeclaration
    {
        public string Name { get; }
        public FieldInfo[] Fields { get; }

        public NativeBindingDeclaration(string name, FieldInfo[] fields)
        {
            Name = name;
            Fields = fields;
        }
    }

    internal class FieldInfo
    {
        public string Type { get; }
        public string Name { get; }

        public FieldInfo(string type, string name)
        {
            Type = type;
            Name = name;
        }
    }

    internal class ErrorCodeDeclaration
    {
        public string Name { get; }
        public EnumMemberInfo[] Members { get; }

        public ErrorCodeDeclaration(string name, EnumMemberInfo[] members)
        {
            Name = name;
            Members = members;
        }
    }

    internal class EnumMemberInfo
    {
        public string Name { get; }
        public string? Value { get; }

        public EnumMemberInfo(string name, string? value = null)
        {
            Name = name;
            Value = value;
        }
    }
}