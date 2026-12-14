using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

[assembly: System.Runtime.Versioning.TargetFramework(
    ".NETStandard,Version=v2.0",
    FrameworkDisplayName = ".NET Standard 2.0")]

namespace BabyCheese.Lottie.Tooling
{
    [Generator]
    public sealed class LibraryImportGenerator : ISourceGenerator
    {
        private const string LibraryImportMetadataName = "System.Runtime.InteropServices.LibraryImportAttribute";
        private const string StringMarshallingMetadataName = "System.Runtime.InteropServices.StringMarshalling";
        private const string CompatibilityMarkerName = "__BabyCheeseLibraryImportGenerator";
        private const string CompatibilityMarkerValue = "BabyCheese.Lottie.LibraryImportGenerator.v1";

        private static readonly DiagnosticDescriptor InvalidDeclaration = new DiagnosticDescriptor(
            "BCLIG001",
            "Unsupported LibraryImport declaration",
            "LibraryImport method '{0}' has an unsupported declaration: {1}",
            "Interop",
            DiagnosticSeverity.Error,
            true);

        private static readonly DiagnosticDescriptor InvalidArguments = new DiagnosticDescriptor(
            "BCLIG002",
            "Invalid LibraryImport arguments",
            "LibraryImport method '{0}' has invalid attribute arguments: {1}",
            "Interop",
            DiagnosticSeverity.Error,
            true);

        private static readonly DiagnosticDescriptor UnsupportedOption = new DiagnosticDescriptor(
            "BCLIG003",
            "Unsupported LibraryImport option",
            "LibraryImport method '{0}' uses an unsupported interop option: {1}",
            "Interop",
            DiagnosticSeverity.Error,
            true);

        private static readonly DiagnosticDescriptor NonBlittableType = new DiagnosticDescriptor(
            "BCLIG004",
            "Non-blittable LibraryImport signature",
            "LibraryImport method '{0}' uses a non-blittable type: {1}",
            "Interop",
            DiagnosticSeverity.Error,
            true);

        private static readonly DiagnosticDescriptor UnsupportedParameter = new DiagnosticDescriptor(
            "BCLIG005",
            "Unsupported LibraryImport parameter",
            "LibraryImport method '{0}' has an unsupported parameter: {1}",
            "Interop",
            DiagnosticSeverity.Error,
            true);

        public void Initialize(GeneratorInitializationContext context)
        {
            context.RegisterForSyntaxNotifications(() => new LibraryImportSyntaxReceiver());
        }

        public void Execute(GeneratorExecutionContext context)
        {
            // A newer framework is expected to provide its matching generator. Emitting either
            // the compatibility attribute or an implementation there would create conflicts.
            // Unity's reference set contains an internal BCL-shaped attribute, which is not
            // usable by source and must not suppress this compatibility generator.
            INamedTypeSymbol existingLibraryImport =
                context.Compilation.GetTypeByMetadataName(LibraryImportMetadataName);
            bool hasUsableLibraryImport =
                IsUsableFromCurrentAssembly(context.Compilation, existingLibraryImport);
            if (hasUsableLibraryImport && !IsCompatibilityAttribute(existingLibraryImport))
            {
                return;
            }

            LibraryImportSyntaxReceiver receiver = context.SyntaxReceiver as LibraryImportSyntaxReceiver;
            if (receiver == null || receiver.Candidates.Count == 0)
            {
                return;
            }

            if (!hasUsableLibraryImport)
            {
                context.AddSource(
                    "BabyCheese.LibraryImportAttribute.g.cs",
                    SourceText.From(CreateCompatibilityAttribute(
                        !IsUsableFromCurrentAssembly(
                            context.Compilation,
                            context.Compilation.GetTypeByMetadataName(StringMarshallingMetadataName))), Encoding.UTF8));
            }

            for (int i = 0; i < receiver.Candidates.Count; i++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                GenerateMethod(context, receiver.Candidates[i]);
            }
        }

        private static void GenerateMethod(GeneratorExecutionContext context, MethodDeclarationSyntax syntax)
        {
            SemanticModel semanticModel = context.Compilation.GetSemanticModel(syntax.SyntaxTree);
            IMethodSymbol method = semanticModel.GetDeclaredSymbol(syntax, context.CancellationToken);
            if (method == null)
            {
                Report(context, InvalidDeclaration, syntax.Identifier.GetLocation(), syntax.Identifier.ValueText,
                    "the compiler could not bind the method declaration");
                return;
            }

            string reason;
            if (!ValidateDeclaration(method, syntax, context.CancellationToken, out reason))
            {
                Report(context, InvalidDeclaration, syntax.Identifier.GetLocation(), method.Name, reason);
                return;
            }

            AttributeSyntax libraryImportAttribute;
            if (!FindLibraryImportAttribute(context, method, syntax, out libraryImportAttribute))
            {
                return;
            }

            ImportSettings settings;
            DiagnosticDescriptor settingsDiagnostic;
            if (!TryReadSettings(semanticModel, libraryImportAttribute, out settings, out settingsDiagnostic, out reason))
            {
                Report(context, settingsDiagnostic, libraryImportAttribute.GetLocation(), method.Name, reason);
                return;
            }

            if (!ValidateSignature(context, method, syntax))
            {
                return;
            }

            string identity = method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            string suffix = StableHash(identity).ToString("x16", CultureInfo.InvariantCulture);
            string source = CreateImplementation(method, settings, suffix);
            context.AddSource("BabyCheese.LibraryImport." + suffix + ".g.cs", SourceText.From(source, Encoding.UTF8));
        }

        private static bool ValidateDeclaration(
            IMethodSymbol method,
            MethodDeclarationSyntax syntax,
            System.Threading.CancellationToken cancellationToken,
            out string reason)
        {
            if (method.MethodKind != MethodKind.Ordinary || !method.IsStatic)
            {
                reason = "it must be an ordinary static method";
                return false;
            }

            if (!HasModifier(syntax.Modifiers, SyntaxKind.PartialKeyword))
            {
                reason = "it must be declared partial";
                return false;
            }

            if (syntax.Body != null || syntax.ExpressionBody != null ||
                HasModifier(syntax.Modifiers, SyntaxKind.ExternKeyword))
            {
                reason = "the defining declaration must have no body and must not be extern";
                return false;
            }

            if (method.PartialImplementationPart != null)
            {
                reason = "it already has a partial implementation";
                return false;
            }

            if (method.IsGenericMethod || method.IsVararg)
            {
                reason = "generic and variable-argument methods are not supported";
                return false;
            }

            if (method.ReturnsByRef || method.ReturnsByRefReadonly)
            {
                reason = "ref return values are not supported";
                return false;
            }

            if (method.ExplicitInterfaceImplementations.Length != 0)
            {
                reason = "explicit interface implementations are not supported";
                return false;
            }

            for (INamedTypeSymbol type = method.ContainingType; type != null; type = type.ContainingType)
            {
                if (type.TypeKind != TypeKind.Class || type.Arity != 0)
                {
                    reason = "every containing type must be a non-generic class";
                    return false;
                }

                bool hasPartialClassDeclaration = false;
                for (int i = 0; i < type.DeclaringSyntaxReferences.Length; i++)
                {
                    ClassDeclarationSyntax declaration =
                        type.DeclaringSyntaxReferences[i].GetSyntax(cancellationToken) as ClassDeclarationSyntax;
                    if (declaration != null && HasModifier(declaration.Modifiers, SyntaxKind.PartialKeyword))
                    {
                        hasPartialClassDeclaration = true;
                        break;
                    }
                }

                if (!hasPartialClassDeclaration)
                {
                    reason = "every containing class must be partial so generated code can reopen it";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        private static bool FindLibraryImportAttribute(
            GeneratorExecutionContext context,
            IMethodSymbol method,
            MethodDeclarationSyntax syntax,
            out AttributeSyntax libraryImportAttribute)
        {
            libraryImportAttribute = null;
            for (int listIndex = 0; listIndex < syntax.AttributeLists.Count; listIndex++)
            {
                AttributeListSyntax list = syntax.AttributeLists[listIndex];
                for (int attributeIndex = 0; attributeIndex < list.Attributes.Count; attributeIndex++)
                {
                    AttributeSyntax attribute = list.Attributes[attributeIndex];
                    if (IsLibraryImportName(attribute.Name))
                    {
                        if (libraryImportAttribute != null)
                        {
                            Report(context, InvalidArguments, attribute.GetLocation(), method.Name,
                                "only one LibraryImport attribute is allowed");
                            return false;
                        }

                        libraryImportAttribute = attribute;
                    }
                    else
                    {
                        Report(context, UnsupportedOption, attribute.GetLocation(), method.Name,
                            "method or return attribute '" + attribute.Name + "' is not translated by the compatibility generator");
                        return false;
                    }
                }
            }

            if (libraryImportAttribute == null)
            {
                Report(context, InvalidArguments, syntax.Identifier.GetLocation(), method.Name,
                    "the LibraryImport attribute could not be found");
                return false;
            }

            return true;
        }

        private static bool TryReadSettings(
            SemanticModel semanticModel,
            AttributeSyntax attribute,
            out ImportSettings settings,
            out DiagnosticDescriptor diagnostic,
            out string reason)
        {
            settings = new ImportSettings();
            diagnostic = InvalidArguments;
            reason = null;

            if (attribute.ArgumentList == null || attribute.ArgumentList.Arguments.Count == 0)
            {
                reason = "a constant native library name is required";
                return false;
            }

            bool hasLibraryName = false;
            bool hasEntryPoint = false;
            bool hasSetLastError = false;

            for (int i = 0; i < attribute.ArgumentList.Arguments.Count; i++)
            {
                AttributeArgumentSyntax argument = attribute.ArgumentList.Arguments[i];
                string name = null;
                bool propertyAssignment = argument.NameEquals != null;
                if (propertyAssignment)
                {
                    name = argument.NameEquals.Name.Identifier.ValueText;
                }
                else if (argument.NameColon != null)
                {
                    name = argument.NameColon.Name.Identifier.ValueText;
                }

                if (name == null || (!propertyAssignment && name == "libraryName"))
                {
                    if (hasLibraryName || (name == null && i != 0))
                    {
                        reason = "exactly one library name constructor argument is supported";
                        return false;
                    }

                    Optional<object> constant = semanticModel.GetConstantValue(argument.Expression);
                    if (!constant.HasValue || !(constant.Value is string))
                    {
                        reason = "the native library name must be a non-null compile-time string constant";
                        return false;
                    }

                    settings.LibraryName = (string)constant.Value;
                    hasLibraryName = true;
                    continue;
                }

                if (!propertyAssignment)
                {
                    reason = "unknown constructor argument '" + name + "'";
                    return false;
                }

                if (name == "EntryPoint")
                {
                    if (hasEntryPoint)
                    {
                        reason = "EntryPoint may only be assigned once";
                        return false;
                    }

                    Optional<object> constant = semanticModel.GetConstantValue(argument.Expression);
                    if (!constant.HasValue || !(constant.Value is string))
                    {
                        reason = "EntryPoint must be a non-null compile-time string constant";
                        return false;
                    }

                    settings.EntryPoint = (string)constant.Value;
                    hasEntryPoint = true;
                    continue;
                }

                if (name == "SetLastError")
                {
                    if (hasSetLastError)
                    {
                        reason = "SetLastError may only be assigned once";
                        return false;
                    }

                    Optional<object> constant = semanticModel.GetConstantValue(argument.Expression);
                    if (!constant.HasValue || !(constant.Value is bool))
                    {
                        reason = "SetLastError must be a compile-time Boolean constant";
                        return false;
                    }

                    settings.SetLastError = (bool)constant.Value;
                    hasSetLastError = true;
                    continue;
                }

                diagnostic = UnsupportedOption;
                if (name == "StringMarshalling" || name == "StringMarshallingCustomType")
                {
                    reason = name + " is not supported because this generator accepts only blittable signatures";
                }
                else
                {
                    reason = "attribute property '" + name + "' is not translated by the compatibility generator";
                }

                return false;
            }

            if (!hasLibraryName)
            {
                reason = "a constant native library name is required";
                return false;
            }

            return true;
        }

        private static bool ValidateSignature(
            GeneratorExecutionContext context,
            IMethodSymbol method,
            MethodDeclarationSyntax syntax)
        {
            string reason;
            if (!method.ReturnsVoid && !IsBlittable(method.ReturnType, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), out reason))
            {
                Report(context, NonBlittableType, syntax.ReturnType.GetLocation(), method.Name,
                    "return type '" + method.ReturnType.ToDisplayString() + "' " + reason);
                return false;
            }

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                IParameterSymbol parameter = method.Parameters[i];
                ParameterSyntax parameterSyntax = syntax.ParameterList.Parameters[i];
                if (parameter.IsParams || HasModifier(parameterSyntax.Modifiers, SyntaxKind.ThisKeyword))
                {
                    Report(context, UnsupportedParameter, parameterSyntax.GetLocation(), method.Name,
                        "'" + parameter.Name + "' cannot use params or this");
                    return false;
                }

                if (parameterSyntax.AttributeLists.Count != 0)
                {
                    Report(context, UnsupportedParameter, parameterSyntax.GetLocation(), method.Name,
                        "attributes on parameter '" + parameter.Name + "' are not translated");
                    return false;
                }

                if (parameter.RefKind != RefKind.None && parameter.RefKind != RefKind.Ref &&
                    parameter.RefKind != RefKind.Out && parameter.RefKind != RefKind.In)
                {
                    Report(context, UnsupportedParameter, parameterSyntax.GetLocation(), method.Name,
                        "parameter '" + parameter.Name + "' has an unsupported ref modifier");
                    return false;
                }

                if (!IsBlittable(parameter.Type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), out reason))
                {
                    Report(context, NonBlittableType, parameterSyntax.Type.GetLocation(), method.Name,
                        "parameter '" + parameter.Name + "' of type '" + parameter.Type.ToDisplayString() + "' " + reason);
                    return false;
                }
            }

            return true;
        }

        private static bool IsBlittable(ITypeSymbol type, HashSet<ITypeSymbol> visiting, out string reason)
        {
            switch (type.SpecialType)
            {
                case SpecialType.System_SByte:
                case SpecialType.System_Byte:
                case SpecialType.System_Int16:
                case SpecialType.System_UInt16:
                case SpecialType.System_Int32:
                case SpecialType.System_UInt32:
                case SpecialType.System_Int64:
                case SpecialType.System_UInt64:
                case SpecialType.System_Single:
                case SpecialType.System_Double:
                case SpecialType.System_IntPtr:
                case SpecialType.System_UIntPtr:
                    reason = null;
                    return true;
                case SpecialType.System_Boolean:
                case SpecialType.System_Char:
                    reason = "is runtime-marshalled and therefore not accepted as blittable";
                    return false;
                case SpecialType.System_Decimal:
                case SpecialType.System_String:
                case SpecialType.System_Object:
                    reason = "is not a supported blittable ABI type";
                    return false;
            }

            if (type.TypeKind == TypeKind.Pointer || type.TypeKind == TypeKind.FunctionPointer)
            {
                reason = null;
                return true;
            }

            if (type.TypeKind == TypeKind.Enum)
            {
                INamedTypeSymbol enumType = (INamedTypeSymbol)type;
                return IsBlittable(enumType.EnumUnderlyingType, visiting, out reason);
            }

            INamedTypeSymbol named = type as INamedTypeSymbol;
            if (named == null || named.TypeKind != TypeKind.Struct)
            {
                reason = "is a managed, generic, or otherwise unsupported ABI type";
                return false;
            }

            if (named.IsGenericType || named.IsRefLikeType)
            {
                reason = "is a generic or ref-like struct";
                return false;
            }

            // Roslyn does not surface CLI layout flags as StructLayoutAttribute data for
            // metadata types. Recursing their fields alone would incorrectly accept types
            // such as DateTime, which Mono cannot marshal as an unmanaged structure.
            if (named.DeclaringSyntaxReferences.Length == 0)
            {
                reason = "comes from metadata and its native layout cannot be proven by this compatibility generator";
                return false;
            }

            if (HasAutoLayout(named))
            {
                reason = "uses LayoutKind.Auto";
                return false;
            }

            if (!visiting.Add(named))
            {
                reason = "contains a recursive value-type layout";
                return false;
            }

            foreach (ISymbol member in named.GetMembers())
            {
                IFieldSymbol field = member as IFieldSymbol;
                if (field == null || field.IsStatic)
                {
                    continue;
                }

                string fieldReason;
                if (!IsBlittable(field.Type, visiting, out fieldReason))
                {
                    visiting.Remove(named);
                    reason = "contains field '" + field.Name + "' whose type '" +
                        field.Type.ToDisplayString() + "' " + fieldReason;
                    return false;
                }
            }

            visiting.Remove(named);
            reason = null;
            return true;
        }

        private static bool HasAutoLayout(INamedTypeSymbol type)
        {
            foreach (AttributeData attribute in type.GetAttributes())
            {
                if (attribute.AttributeClass == null ||
                    attribute.AttributeClass.ToDisplayString() != "System.Runtime.InteropServices.StructLayoutAttribute" ||
                    attribute.ConstructorArguments.Length == 0 || attribute.ConstructorArguments[0].Value == null)
                {
                    continue;
                }

                try
                {
                    return Convert.ToInt32(attribute.ConstructorArguments[0].Value, CultureInfo.InvariantCulture) == 3;
                }
                catch (Exception)
                {
                    return true;
                }
            }

            return false;
        }

        private static string CreateImplementation(IMethodSymbol method, ImportSettings settings, string suffix)
        {
            StringBuilder source = new StringBuilder();
            source.AppendLine("// <auto-generated/>");
            source.AppendLine("#pragma warning disable");

            int indent = 0;
            if (!method.ContainingNamespace.IsGlobalNamespace)
            {
                source.Append("namespace ").Append(method.ContainingNamespace.ToDisplayString()).AppendLine();
                source.AppendLine("{");
                indent++;
            }

            List<INamedTypeSymbol> containingTypes = new List<INamedTypeSymbol>();
            for (INamedTypeSymbol type = method.ContainingType; type != null; type = type.ContainingType)
            {
                containingTypes.Add(type);
            }

            containingTypes.Reverse();
            for (int i = 0; i < containingTypes.Count; i++)
            {
                INamedTypeSymbol type = containingTypes[i];
                AppendIndent(source, indent);
                if (type.IsStatic)
                {
                    source.Append("static ");
                }

                if (i == containingTypes.Count - 1 && RequiresUnsafeContext(method))
                {
                    source.Append("unsafe ");
                }

                source.Append("partial class ").Append(EscapeIdentifier(type.Name)).AppendLine();
                AppendIndent(source, indent);
                source.AppendLine("{");
                indent++;
            }

            string helperName = "__PInvoke_" + method.Name + "_" + suffix;
            string entryPoint = settings.EntryPoint ?? method.Name;
            AppendIndent(source, indent);
            source.Append("[global::System.Runtime.InteropServices.DllImport(")
                .Append(Quote(settings.LibraryName))
                .Append(", EntryPoint = ").Append(Quote(entryPoint))
                .Append(", ExactSpelling = true, SetLastError = ")
                .Append(settings.SetLastError ? "true" : "false").AppendLine(")] ");
            AppendIndent(source, indent);
            source.Append("private static extern ").Append(TypeName(method.ReturnType)).Append(' ')
                .Append(helperName).Append('(');
            AppendParameters(source, method);
            source.AppendLine(");");
            source.AppendLine();

            AppendIndent(source, indent);
            source.Append(AccessibilityText(method.DeclaredAccessibility)).Append(" static partial ")
                .Append(TypeName(method.ReturnType)).Append(' ').Append(EscapeIdentifier(method.Name)).Append('(');
            AppendParameters(source, method);
            source.AppendLine(")");
            AppendIndent(source, indent);
            source.AppendLine("{");
            AppendIndent(source, indent + 1);
            if (!method.ReturnsVoid)
            {
                source.Append("return ");
            }

            source.Append(helperName).Append('(');
            AppendArguments(source, method);
            source.AppendLine(");");
            AppendIndent(source, indent);
            source.AppendLine("}");

            for (int i = containingTypes.Count - 1; i >= 0; i--)
            {
                indent--;
                AppendIndent(source, indent);
                source.AppendLine("}");
            }

            if (!method.ContainingNamespace.IsGlobalNamespace)
            {
                indent--;
                AppendIndent(source, indent);
                source.AppendLine("}");
            }

            return source.ToString();
        }

        private static void AppendParameters(StringBuilder source, IMethodSymbol method)
        {
            for (int i = 0; i < method.Parameters.Length; i++)
            {
                if (i != 0)
                {
                    source.Append(", ");
                }

                IParameterSymbol parameter = method.Parameters[i];
                source.Append(RefPrefix(parameter.RefKind)).Append(TypeName(parameter.Type)).Append(' ')
                    .Append(EscapeIdentifier(parameter.Name));
            }
        }

        private static void AppendArguments(StringBuilder source, IMethodSymbol method)
        {
            for (int i = 0; i < method.Parameters.Length; i++)
            {
                if (i != 0)
                {
                    source.Append(", ");
                }

                IParameterSymbol parameter = method.Parameters[i];
                source.Append(RefPrefix(parameter.RefKind)).Append(EscapeIdentifier(parameter.Name));
            }
        }

        private static string RefPrefix(RefKind refKind)
        {
            if (refKind == RefKind.Ref)
            {
                return "ref ";
            }

            if (refKind == RefKind.Out)
            {
                return "out ";
            }

            if (refKind == RefKind.In)
            {
                return "in ";
            }

            return string.Empty;
        }

        private static string TypeName(ITypeSymbol type)
        {
            return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }

        private static bool RequiresUnsafeContext(IMethodSymbol method)
        {
            if (method.ReturnType.TypeKind == TypeKind.Pointer ||
                method.ReturnType.TypeKind == TypeKind.FunctionPointer)
            {
                return true;
            }

            for (int i = 0; i < method.Parameters.Length; i++)
            {
                TypeKind kind = method.Parameters[i].Type.TypeKind;
                if (kind == TypeKind.Pointer || kind == TypeKind.FunctionPointer)
                {
                    return true;
                }
            }

            return false;
        }

        private static string AccessibilityText(Accessibility accessibility)
        {
            switch (accessibility)
            {
                case Accessibility.Public:
                    return "public";
                case Accessibility.Internal:
                    return "internal";
                case Accessibility.Protected:
                    return "protected";
                case Accessibility.ProtectedAndInternal:
                    return "private protected";
                case Accessibility.ProtectedOrInternal:
                    return "protected internal";
                default:
                    return "private";
            }
        }

        private static string EscapeIdentifier(string identifier)
        {
            if (SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ||
                SyntaxFacts.GetContextualKeywordKind(identifier) != SyntaxKind.None)
            {
                return "@" + identifier;
            }

            return identifier;
        }

        private static string Quote(string value)
        {
            return SyntaxFactory.Literal(value).ToFullString();
        }

        private static void AppendIndent(StringBuilder source, int indent)
        {
            source.Append(' ', indent * 4);
        }

        private static bool HasModifier(SyntaxTokenList modifiers, SyntaxKind kind)
        {
            for (int i = 0; i < modifiers.Count; i++)
            {
                if (modifiers[i].IsKind(kind))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsUsableFromCurrentAssembly(Compilation compilation, INamedTypeSymbol type)
        {
            return type != null && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly);
        }

        private static bool IsCompatibilityAttribute(INamedTypeSymbol type)
        {
            if (type == null)
            {
                return false;
            }

            foreach (ISymbol member in type.GetMembers(CompatibilityMarkerName))
            {
                IFieldSymbol field = member as IFieldSymbol;
                if (field != null && field.IsConst &&
                    string.Equals(field.ConstantValue as string, CompatibilityMarkerValue, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsLibraryImportName(NameSyntax name)
        {
            SimpleNameSyntax simpleName = name as SimpleNameSyntax;
            if (simpleName == null)
            {
                QualifiedNameSyntax qualified = name as QualifiedNameSyntax;
                if (qualified != null)
                {
                    simpleName = qualified.Right;
                }
                else
                {
                    AliasQualifiedNameSyntax aliased = name as AliasQualifiedNameSyntax;
                    if (aliased != null)
                    {
                        simpleName = aliased.Name;
                    }
                }
            }

            if (simpleName == null)
            {
                return false;
            }

            string identifier = simpleName.Identifier.ValueText;
            return identifier == "LibraryImport" || identifier == "LibraryImportAttribute";
        }

        private static ulong StableHash(string value)
        {
            const ulong offset = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            ulong hash = offset;
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                hash ^= (byte)character;
                hash *= prime;
                hash ^= (byte)(character >> 8);
                hash *= prime;
            }

            return hash;
        }

        private static void Report(
            GeneratorExecutionContext context,
            DiagnosticDescriptor descriptor,
            Location location,
            string method,
            string reason)
        {
            context.ReportDiagnostic(Diagnostic.Create(descriptor, location, method, reason));
        }

        private static string CreateCompatibilityAttribute(bool includeStringMarshalling)
        {
            StringBuilder source = new StringBuilder();
            source.AppendLine("// <auto-generated/>");
            source.AppendLine("namespace System.Runtime.InteropServices");
            source.AppendLine("{");
            if (includeStringMarshalling)
            {
                source.AppendLine("    public enum StringMarshalling");
                source.AppendLine("    {");
                source.AppendLine("        Custom = 0,");
                source.AppendLine("        Utf8 = 1,");
                source.AppendLine("        Utf16 = 2");
                source.AppendLine("    }");
                source.AppendLine();
            }

            source.AppendLine("    [global::System.AttributeUsage(global::System.AttributeTargets.Method, Inherited = false, AllowMultiple = false)]");
            source.AppendLine("    public sealed class LibraryImportAttribute : global::System.Attribute");
            source.AppendLine("    {");
            source.Append("        public const string ").Append(CompatibilityMarkerName).Append(" = ")
                .Append(Quote(CompatibilityMarkerValue)).AppendLine(";");
            source.AppendLine();
            source.AppendLine("        public LibraryImportAttribute(string libraryName)");
            source.AppendLine("        {");
            source.AppendLine("            LibraryName = libraryName;");
            source.AppendLine("        }");
            source.AppendLine();
            source.AppendLine("        public string LibraryName { get; }");
            source.AppendLine("        public string EntryPoint { get; set; }");
            source.AppendLine("        public bool SetLastError { get; set; }");
            source.AppendLine("        public StringMarshalling StringMarshalling { get; set; }");
            source.AppendLine("        public global::System.Type StringMarshallingCustomType { get; set; }");
            source.AppendLine("    }");
            source.AppendLine("}");
            return source.ToString();
        }

        private sealed class LibraryImportSyntaxReceiver : ISyntaxReceiver
        {
            public readonly List<MethodDeclarationSyntax> Candidates = new List<MethodDeclarationSyntax>();

            public void OnVisitSyntaxNode(SyntaxNode syntaxNode)
            {
                MethodDeclarationSyntax method = syntaxNode as MethodDeclarationSyntax;
                if (method == null)
                {
                    return;
                }

                for (int listIndex = 0; listIndex < method.AttributeLists.Count; listIndex++)
                {
                    SeparatedSyntaxList<AttributeSyntax> attributes = method.AttributeLists[listIndex].Attributes;
                    for (int attributeIndex = 0; attributeIndex < attributes.Count; attributeIndex++)
                    {
                        if (IsLibraryImportName(attributes[attributeIndex].Name))
                        {
                            Candidates.Add(method);
                            return;
                        }
                    }
                }
            }
        }

        private struct ImportSettings
        {
            public string LibraryName;
            public string EntryPoint;
            public bool SetLastError;
        }
    }
}
