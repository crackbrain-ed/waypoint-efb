using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace WayPoint.Tests.Plugins;

/// <summary>One use in a built file: which of its types uses what.</summary>
/// <param name="From">The outermost type of the file; empty when the file names it and no type was found using it.</param>
/// <param name="Type">The full name of the type used.</param>
/// <param name="Member">Null when only the type is named.</param>
/// <param name="Own">The type used is in the file itself.</param>
internal sealed record Use(string From, string Type, string? Member, bool Own)
{
    public string Namespace => Type.LastIndexOf('.') is > 0 and var dot ? Type[..dot] : "";
    public string Name => Type[(Type.LastIndexOf('.') + 1)..];
    public override string ToString() => $"{From} uses {Type}{(Member is null ? "" : "." + Member)}";
}

/// <summary>A built program file read as data: nothing of it is loaded or run.</summary>
internal sealed class BuiltFile
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);

    private readonly MetadataReader _file;
    private readonly PEReader _pe;
    private readonly HashSet<Use> _uses = [];

    /// <summary>The outermost types of the file.</summary>
    public IReadOnlyList<(string Namespace, string Name)> Types { get; }

    public IReadOnlyCollection<Use> Uses => _uses;

    /// <summary>The names of the libraries it refers to.</summary>
    public IReadOnlyList<string> References { get; }

    /// <summary>The methods that are Windows' own, whichever way they were declared.</summary>
    public IReadOnlyList<string> NativeCalls { get; }

    public BuiltFile(string path)
    {
        using var pe = _pe = new PEReader(new MemoryStream(File.ReadAllBytes(path)));
        _file = pe.GetMetadataReader();
        Types = _file.TypeDefinitions.Select(_file.GetTypeDefinition).Where(t => t.GetDeclaringType().IsNil)
            .Select(t => (_file.GetString(t.Namespace), _file.GetString(t.Name))).Where(t => t.Item2 != "<Module>").ToList();
        NativeCalls = _file.MethodDefinitions.Where(m => (_file.GetMethodDefinition(m).Attributes & MethodAttributes.PinvokeImpl) != 0)
            .Select(m => $"{Outermost(_file.GetMethodDefinition(m).GetDeclaringType())}.{_file.GetString(_file.GetMethodDefinition(m).Name)}").ToList();
        References = _file.AssemblyReferences.Select(r => _file.GetString(_file.GetAssemblyReference(r).Name)).ToList();
        foreach (var handle in _file.TypeDefinitions) Read(handle);
        Attributes("", _file.GetAssemblyDefinition().GetCustomAttributes());
        Attributes("", _file.GetModuleDefinition().GetCustomAttributes());
        // What no type was seen to use is still a use.
        var seen = _uses.Select(u => u.Type).ToHashSet();
        foreach (var name in _file.TypeReferences.Select(NameOf).Where(n => !seen.Contains(n))) _uses.Add(new("", name, null, false));
    }

    private void Read(TypeDefinitionHandle handle)
    {
        var (type, from) = (_file.GetTypeDefinition(handle), Outermost(handle));
        var names = new Names(this, from);
        Token(from, type.BaseType);
        foreach (var i in type.GetInterfaceImplementations()) Token(from, _file.GetInterfaceImplementation(i).Interface);
        Attributes(from, type.GetCustomAttributes());
        Generics(from, type.GetGenericParameters());
        foreach (var f in type.GetFields().Select(_file.GetFieldDefinition))
        {
            f.DecodeSignature(names, null);
            Attributes(from, f.GetCustomAttributes());
        }
        foreach (var p in type.GetProperties().Select(_file.GetPropertyDefinition)) Attributes(from, p.GetCustomAttributes());
        foreach (var m in type.GetMethods().Select(_file.GetMethodDefinition))
        {
            m.DecodeSignature(names, null);
            Attributes(from, m.GetCustomAttributes());
            Generics(from, m.GetGenericParameters());
            foreach (var p in m.GetParameters()) Attributes(from, _file.GetParameter(p).GetCustomAttributes());
            if (m.RelativeVirtualAddress == 0) continue;
            var body = _pe.GetMethodBody(m.RelativeVirtualAddress);
            if (!body.LocalSignature.IsNil) _file.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(names, null);
            foreach (var region in body.ExceptionRegions) if (!region.CatchType.IsNil) Token(from, region.CatchType);
            Body(from, body.GetILBytes()!);
        }
    }

    private void Attributes(string from, CustomAttributeHandleCollection all)
    {
        foreach (var a in all) Token(from, _file.GetCustomAttribute(a).Constructor);
    }

    private void Generics(string from, GenericParameterHandleCollection all)
    {
        foreach (var g in all.Select(_file.GetGenericParameter))
        {
            Attributes(from, g.GetCustomAttributes());
            foreach (var c in g.GetConstraints()) Token(from, _file.GetGenericParameterConstraint(c).Type);
        }
    }

    private void Body(string from, byte[] il)
    {
        for (var at = 0; at < il.Length;)
        {
            var code = Codes[il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at]];
            at += code.Size;
            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)
                Token(from, MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at)));
            else if (code.OperandType == OperandType.InlineSig)
                _uses.Add(new(from, "System.IntPtr", "calli", false));
            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
        }
    }

    /// <summary>Notes what a token stands for: a type, a member of one, or either with type arguments.</summary>
    private void Token(string from, EntityHandle token, string? member = null)
    {
        if (token.IsNil) return;
        var names = new Names(this, from);
        switch (token.Kind)
        {
            case HandleKind.TypeDefinition:
                _uses.Add(new(from, Outermost((TypeDefinitionHandle)token), member, true));
                break;
            case HandleKind.TypeReference:
                _uses.Add(new(from, NameOf((TypeReferenceHandle)token), member, false));
                break;
            case HandleKind.TypeSpecification:
                var spec = _file.GetTypeSpecification((TypeSpecificationHandle)token);
                var made = spec.DecodeSignature(names, null);
                if (member is not null && made is { } of) _uses.Add(of with { Member = member });
                break;
            case HandleKind.MemberReference:
                var reference = _file.GetMemberReference((MemberReferenceHandle)token);
                if (reference.GetKind() == MemberReferenceKind.Method) reference.DecodeMethodSignature(names, null);
                else reference.DecodeFieldSignature(names, null);
                Token(from, reference.Parent, _file.GetString(reference.Name));
                break;
            case HandleKind.MethodDefinition:
                var method = _file.GetMethodDefinition((MethodDefinitionHandle)token);
                Token(from, method.GetDeclaringType(), _file.GetString(method.Name));
                break;
            case HandleKind.FieldDefinition:
                var field = _file.GetFieldDefinition((FieldDefinitionHandle)token);
                Token(from, field.GetDeclaringType(), _file.GetString(field.Name));
                break;
            case HandleKind.MethodSpecification:
                var generic = _file.GetMethodSpecification((MethodSpecificationHandle)token);
                generic.DecodeSignature(names, null);
                Token(from, generic.Method);
                break;
            default:
                throw new NotSupportedException($"{token.Kind} is not read");
        }
    }

    private string Outermost(TypeDefinitionHandle handle)
    {
        var type = _file.GetTypeDefinition(handle);
        while (!type.GetDeclaringType().IsNil) type = _file.GetTypeDefinition(type.GetDeclaringType());
        return Full(_file.GetString(type.Namespace), _file.GetString(type.Name));
    }

    private string NameOf(TypeReferenceHandle handle)
    {
        var type = _file.GetTypeReference(handle);
        while (type.ResolutionScope.Kind == HandleKind.TypeReference) type = _file.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);
        return Full(_file.GetString(type.Namespace), _file.GetString(type.Name));
    }

    private static string Full(string space, string name) => space.Length == 0 ? name : $"{space}.{name}";

    /// <summary>Notes each type a signature names, and gives back the one it is about.</summary>
    private sealed class Names(BuiltFile file, string from) : ISignatureTypeProvider<Use?, object?>
    {
        private Use Seen(Use use)
        {
            file._uses.Add(use);
            return use;
        }

        public Use? GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Seen(new(from, file.Outermost(handle), null, true));
        public Use? GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Seen(new(from, file.NameOf(handle), null, false));
        public Use? GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, context);
        public Use? GetGenericInstantiation(Use? genericType, ImmutableArray<Use?> typeArguments) => genericType;
        public Use? GetPrimitiveType(PrimitiveTypeCode typeCode) => null;
        public Use? GetSZArrayType(Use? elementType) => elementType;
        public Use? GetArrayType(Use? elementType, ArrayShape shape) => elementType;
        public Use? GetByReferenceType(Use? elementType) => elementType;
        public Use? GetPointerType(Use? elementType) => elementType;
        public Use? GetPinnedType(Use? elementType) => elementType;
        public Use? GetModifiedType(Use? modifier, Use? unmodifiedType, bool isRequired) => unmodifiedType;
        public Use? GetFunctionPointerType(MethodSignature<Use?> signature) => Seen(new(from, "System.IntPtr", "calli", false));
        public Use? GetGenericMethodParameter(object? genericContext, int index) => null;
        public Use? GetGenericTypeParameter(object? genericContext, int index) => null;
    }
}
