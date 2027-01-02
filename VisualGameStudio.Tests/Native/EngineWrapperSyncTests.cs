using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace VisualGameStudio.Tests.Native;

/// <summary>
/// The whole engine surface against the whole VB.NET wrapper: every <c>__declspec(dllexport)</c> in
/// framework.h has exactly one <c>&lt;DllImport&gt;</c> in RaylibWrapper, and the two agree on
/// parameter count, parameter kinds and return kind.
///
/// <para>A wrong declaration compiles on both sides and only fails when a game calls it: a missing
/// export throws <see cref="EntryPointNotFoundException"/>, a wrong signature reads garbage. Text
/// only, so it runs on every platform without the native DLL.</para>
/// </summary>
[TestFixture]
public class EngineWrapperSyncTests
{
    private sealed record Signature(string Where, string[] Parameters, string Return, string Attribute = "");

    /// <summary>The header spells raylib's Camera3D by its typedef.</summary>
    private static readonly Dictionary<string, string> CppKinds = new()
    {
        ["void"] = "void", ["int"] = "i32", ["unsigned int"] = "i32", ["float"] = "f32", ["double"] = "f64",
        ["bool"] = "bool8", ["unsigned char"] = "i8", ["char"] = "i8", ["long"] = "i32", ["unsigned long"] = "i32",
        ["long long"] = "i64", ["unsigned long long"] = "i64", ["short"] = "i16", ["unsigned short"] = "i16",
        ["Camera"] = "Camera3D",
    };

    private static readonly Dictionary<string, string> VbKinds = new()
    {
        ["Integer"] = "i32", ["UInteger"] = "i32", ["Single"] = "f32", ["Double"] = "f64", ["Byte"] = "i8",
        ["SByte"] = "i8", ["Long"] = "i64", ["ULong"] = "i64", ["Short"] = "i16", ["UShort"] = "i16",
        ["IntPtr"] = "pointer", ["String"] = "text", ["StringBuilder"] = "text buffer",
        ["System.Text.StringBuilder"] = "text buffer",
    };

    /// <summary>Text the engine only reads, whose C type does not say so: (export, parameter number).</summary>
    private static readonly HashSet<(string, int)> ReadOnlyText =
    [
        ("Framework_DecodeDataBase64", 1), // const unsigned char*, holding base64 text
        ("Framework_SaveFileText", 2),     // raylib 5.5 declares it char*, without const
    ];

    [Test]
    public void EveryEngineExport_HasAMatchingWrapperDeclaration()
    {
        var problems = Compare(ReadHeader(), ReadWrapper(), ParseTypedefs(HeaderText()), ParseDelegates(WrapperText()));

        Assert.That(problems, Is.Empty,
            "framework.h and RaylibWrapper disagree:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    /// <summary>
    /// The scan above passes on an empty scan. Every line that says dllexport or DllImport must
    /// have been parsed, so a declaration in a shape the patterns miss fails instead of vanishing.
    /// </summary>
    [Test]
    public void EveryDeclaration_IsActuallyParsed()
    {
        var root = RepoRoot();
        var header = StripCppLineComments(File.ReadAllText(Path.Combine(root, "VisualGameStudioEngine", "framework.h")));
        var wrapper = WrapperFiles(root).Sum(f => Regex.Matches(StripVbCommentLines(File.ReadAllText(f)), @"<DllImport\(").Count);

        Assert.Multiple(() =>
        {
            Assert.That(ParseHeader(header).Count, Is.EqualTo(Regex.Matches(header, @"__declspec\(dllexport\)").Count));
            Assert.That(ReadWrapper().Count, Is.EqualTo(wrapper));
            Assert.That(wrapper, Is.GreaterThan(2000));
        });
    }

    // Each row is a real way the two sides had drifted.
    [TestCase("void Framework_A(int a);", "Public Sub Framework_A(a As Integer)", "")]
    [TestCase("void Framework_A(int a);", "Public Sub Framework_B(a As Integer)", "missing|no engine export")]
    [TestCase("void Framework_A(int a);", "Public Sub Framework_A(a As Integer, b As Single)", "parameter count")]
    [TestCase("void Framework_A(int a, float b);", "Public Sub Framework_A(a As Single, b As Integer)", "parameter 1|parameter 2")]
    [TestCase("void Framework_A(bool a);", "Public Sub Framework_A(a As Boolean)", "parameter 1")]
    [TestCase("void Framework_A(bool a);", "Public Sub Framework_A(<MarshalAs(UnmanagedType.I1)> a As Boolean)", "")]
    [TestCase("void Framework_A(int* a);", "Public Sub Framework_A(a As Integer)", "parameter 1")]
    [TestCase("void Framework_A(int* a);", "Public Sub Framework_A(ByRef a As Integer)", "")]
    [TestCase("void Framework_A(int* a);", "Public Sub Framework_A(ByRef a As Single)", "parameter 1")]
    [TestCase("void Framework_A(int* a);", "Public Sub Framework_A(a As Integer())", "")]
    [TestCase("void Framework_A(char* a);", "Public Sub Framework_A(a As String)", "parameter 1")]
    [TestCase("void Framework_A(const char* a);", "Public Sub Framework_A(ByRef a As String)", "parameter 1")]
    [TestCase("void Framework_A(const char* a);", "Public Sub Framework_A(a As String)", "")]
    [TestCase("void Framework_A(Cb cb);", "Public Sub Framework_A(cb As Cb)", "")]
    [TestCase("void Framework_A(Cb cb);", "Public Sub Framework_A(cb As IntPtr)", "")]
    [TestCase("void Framework_A(Cb cb);", "Public Sub Framework_A(cb As Other)", "callback")]
    [TestCase("void Framework_A(Cb cb);", "Public Sub Framework_A(cb As Integer)", "callback")]
    [TestCase("void Framework_A(void (*cb)(int id, float value));", "Public Sub Framework_A(cb As Cb)", "")]
    [TestCase("bool Framework_A();", "Public Function Framework_A() As Integer", "return")]
    [TestCase("bool Framework_A();", "Public Sub Framework_A()", "return")]
    [TestCase("const char* Framework_A();", "Public Function Framework_A() As <MarshalAs(UnmanagedType.LPStr)> String", "String return")]
    [TestCase("const char* Framework_A();", "Public Function Framework_A() As IntPtr", "")]
    public void TheComparison_SeesEachKindOfDrift(string cpp, string vb, string expected)
    {
        const string typedef = "typedef void (*Cb)(int id, float value);";
        const string delegates = "Public Delegate Sub Cb(id As Integer, value As Single)\nPublic Delegate Sub Other(value As Single, id As Integer)\n";
        var header = ParseHeader("__declspec(dllexport) " + cpp);
        var wrapper = ParseWrapper("<DllImport(ENGINE_DLL, CallingConvention:=CallingConvention.Cdecl)>\n" + vb + "\n", "test.vb");

        var problems = Compare(header, wrapper, ParseTypedefs(typedef), ParseDelegates(delegates));

        var wanted = expected.Split('|', StringSplitOptions.RemoveEmptyEntries);
        Assert.That(problems, Has.Count.EqualTo(wanted.Length), string.Join(Environment.NewLine, problems));
        for (var i = 0; i < wanted.Length; i++)
            Assert.That(problems[i], Does.Contain(wanted[i]));
    }

    private static List<string> Compare(
        List<(string Name, Signature Sig)> header, List<(string Name, Signature Sig)> wrapper,
        Dictionary<string, Signature> typedefs, Dictionary<string, Signature> delegates)
    {
        var problems = new List<string>();
        var vb = wrapper.ToLookup(w => w.Name, w => w.Sig);
        var exports = header.Select(h => h.Name).ToHashSet();

        foreach (var (name, cpp) in header)
        {
            var found = vb[name].ToList();
            if (found.Count == 0)
            {
                problems.Add($"{name} ({cpp.Where}): missing from RaylibWrapper");
                continue;
            }

            if (found.Count > 1)
                problems.Add($"{name} ({string.Join(", ", found.Select(w => w.Where))}): declared more than once in RaylibWrapper");

            foreach (var w in found)
            {
                var at = $"{name} ({cpp.Where}, {w.Where}): ";
                if (!w.Attribute.Contains("CallingConvention.Cdecl"))
                    problems.Add(at + "the DllImport is not Cdecl");

                if (cpp.Parameters.Length != w.Parameters.Length)
                {
                    problems.Add(at + $"parameter count is {cpp.Parameters.Length} in the engine, {w.Parameters.Length} in VB");
                }
                else
                {
                    for (var i = 0; i < cpp.Parameters.Length; i++)
                    {
                        if (CallbackShape(cpp.Parameters[i], typedefs) is { } native)
                        {
                            var vbType = Regex.Replace(w.Parameters[i], @"^.*\bAs\s+", "");
                            if (vbType != "IntPtr" && !(delegates.TryGetValue(vbType, out var managed) && SameShape(native, managed)))
                                problems.Add(at + $"parameter {i + 1} is the callback '{cpp.Parameters[i]}' in the engine, '{w.Parameters[i]}' in VB");
                            continue;
                        }
                        if (ReadOnlyText.Contains((name, i + 1)) && VbKind(w.Parameters[i]) == "text") continue;
                        if (!SameKind(CppKind(cpp.Parameters[i], named: true), VbKind(w.Parameters[i])))
                            problems.Add(at + $"parameter {i + 1} is '{cpp.Parameters[i]}' in the engine, '{w.Parameters[i]}' in VB");
                    }
                }

                // The marshaller frees a returned String with CoTaskMemFree; the engine owns that memory.
                if (Regex.IsMatch(w.Return, @"\bString$"))
                    problems.Add(at + "String return must be IntPtr, read with Marshal.PtrToStringAnsi");
                else if (!SameKind(CppKind(cpp.Return, named: false), VbKind(w.Return)))
                    problems.Add(at + $"return is '{cpp.Return}' in the engine, '{(w.Return.Length == 0 ? "Sub" : w.Return)}' in VB");
            }
        }

        problems.AddRange(wrapper.Where(w => !exports.Contains(w.Name)).Select(w => $"{w.Name} ({w.Sig.Where}): no engine export has this name"));
        return problems;
    }

    private static string CppKind(string declaration, bool named)
    {
        var t = Regex.Replace(declaration, @"\b(const|struct|enum)\b", " ").Trim();
        if (named) t = Regex.Replace(t, @"(?<=[\s*&])\w+\s*(?<array>\[\w*\])?$", m => m.Groups["array"].Success ? "*" : "");
        var stars = t.Count(c => c is '*' or '&');
        t = Regex.Replace(t.Replace('*', ' ').Replace('&', ' '), @"\s+", " ").Trim();
        if (stars == 1 && t == "char") return Regex.IsMatch(declaration, @"\bconst\b") ? "text" : "text buffer";
        var kind = CppKinds.GetValueOrDefault(t, t);
        return stars == 0 ? kind : stars == 1 && kind != "void" ? "pointer to " + kind : "pointer";
    }

    private static string VbKind(string declaration)
    {
        if (declaration.Length == 0) return "void";
        var oneByte = declaration.Contains("UnmanagedType.I1");
        var t = Regex.Replace(declaration, "<[^>]*>", " ").Trim();
        var indirect = Regex.IsMatch(t, @"\bByRef\b") || t.Contains("()");
        t = Regex.Replace(t, @"^.*\bAs\s+", "").Replace("()", "").Trim();
        var kind = t == "Boolean" ? (oneByte ? "bool8" : "bool32") : VbKinds.GetValueOrDefault(t, t);
        return indirect ? "pointer to " + kind : kind;
    }

    /// <summary>IntPtr and void* accept any pointer; otherwise the pointed-at types must agree.</summary>
    private static bool SameKind(string cpp, string vb)
    {
        if (cpp == vb) return true;
        if (vb == "pointer") return cpp.StartsWith("pointer") || cpp.StartsWith("text");
        if (cpp == "pointer") return vb.StartsWith("pointer to ");
        // A char buffer may also be passed as Byte().
        return cpp == "text buffer" && vb == "pointer to i8";
    }

    private static List<(string, Signature)> ReadHeader() =>
        ParseHeader(HeaderText());

    private static string HeaderText() =>
        StripCppLineComments(File.ReadAllText(Path.Combine(RepoRoot(), "VisualGameStudioEngine", "framework.h")));

    private static string WrapperText() =>
        string.Join("\n", WrapperFiles(RepoRoot()).Select(f => StripVbCommentLines(File.ReadAllText(f))));

    private const string FunctionPointer = @"([\w\s*]+?)\(\s*\*\s*(\w+)\s*\)\s*\(([^()]*)\)";

    private static Signature FromFunctionPointer(Match m)
    {
        var parameters = Split(m.Groups[3].Value);
        return new Signature("", parameters is ["void"] ? [] : parameters, m.Groups[1].Value.Trim());
    }

    private static Dictionary<string, Signature> ParseTypedefs(string text) =>
        Regex.Matches(text, @"(?<=\btypedef\s)" + FunctionPointer + @"\s*;")
            .GroupBy(m => m.Groups[2].Value)
            .ToDictionary(g => g.Key, g => FromFunctionPointer(g.First()));

    private static Dictionary<string, Signature> ParseDelegates(string text) =>
        Regex.Matches(text, @"\bDelegate\s+(Sub|Function)\s+(\w+)\s*\(((?:[^()]|\([^()]*\))*)\)(?:\s*As\s+([^\n]+))?")
            .GroupBy(m => m.Groups[2].Value)
            .ToDictionary(g => g.Key, g => new Signature("", Split(g.First().Groups[3].Value), g.First().Groups[4].Value.Trim()));

    /// <summary>The C signature when the parameter is a function pointer, by typedef or written out.</summary>
    private static Signature? CallbackShape(string parameter, Dictionary<string, Signature> typedefs)
    {
        var inline = Regex.Match(parameter, FunctionPointer);
        return inline.Success ? FromFunctionPointer(inline) : typedefs.GetValueOrDefault(parameter.Split(' ')[0]);
    }

    private static bool SameShape(Signature native, Signature managed) =>
        native.Parameters.Length == managed.Parameters.Length
        && native.Parameters.Zip(managed.Parameters).All(p => SameKind(CppKind(p.First, named: true), VbKind(p.Second)))
        && SameKind(CppKind(native.Return, named: false), VbKind(managed.Return));

    private static List<(string, Signature)> ParseHeader(string text)
    {
        var found = new List<(string, Signature)>();
        var line = LineCounter(text);
        foreach (Match m in Regex.Matches(text, @"__declspec\(dllexport\)\s+([^;()]*?)\b(Framework_\w+)\s*\(([^;]*)\)\s*;"))
        {
            var parameters = Split(m.Groups[3].Value);
            if (parameters is ["void"]) parameters = [];
            found.Add((m.Groups[2].Value, new Signature($"framework.h:{line(m.Index)}", parameters, m.Groups[1].Value.Trim())));
        }
        return found;
    }

    private static List<(string Name, Signature Sig)> ReadWrapper() =>
        WrapperFiles(RepoRoot())
            .SelectMany(f => ParseWrapper(StripVbCommentLines(File.ReadAllText(f)), Path.GetFileName(f)))
            .ToList();

    private static List<(string, Signature)> ParseWrapper(string text, string file)
    {
        var found = new List<(string, Signature)>();
        var line = LineCounter(text);
        foreach (Match m in Regex.Matches(text, @"<DllImport\(([^>]*)\)>[\s_]*(?:Public|Friend|Private)[^\n]*?(Sub|Function)\s+(\w+)\s*\("))
        {
            var start = m.Index + m.Length;
            var end = start;
            for (var depth = 1; depth > 0; end++)
            {
                if (text[end] == '(') depth++;
                if (text[end] == ')') depth--;
            }

            var entryPoint = Regex.Match(m.Groups[1].Value, "EntryPoint\\s*:?=\\s*\"(\\w+)\"");
            var tail = text[end..].Split('\n')[0];
            var returns = Regex.Match(tail, @"^\s*As\s+(.*?)\s*(?:'.*)?$");
            found.Add((entryPoint.Success ? entryPoint.Groups[1].Value : m.Groups[3].Value,
                new Signature($"{file}:{line(m.Index)}", Split(text[start..(end - 1)]),
                    m.Groups[2].Value == "Sub" ? "" : returns.Groups[1].Value, m.Groups[1].Value)));
        }
        return found;
    }

    /// <summary>Splits on commas that are not inside brackets, collapsing whitespace.</summary>
    private static string[] Split(string list)
    {
        var parts = new List<string>();
        var depth = 0;
        var from = 0;
        for (var i = 0; i <= list.Length; i++)
        {
            if (i == list.Length || (list[i] == ',' && depth == 0))
            {
                var part = Regex.Replace(list[from..i], @"\s+", " ").Trim();
                if (part.Length > 0) parts.Add(part);
                from = i + 1;
            }
            else if (list[i] is '(' or '<') depth++;
            else if (list[i] is ')' or '>') depth--;
        }
        return parts.ToArray();
    }

    private static Func<int, int> LineCounter(string text)
    {
        var (at, line) = (0, 1);
        return index =>
        {
            line += text.AsSpan(at, index - at).Count('\n');
            at = index;
            return line;
        };
    }

    // Block comments are NOT stripped: framework.h has "*Ex/*2D" inside line comments, which looks like one.
    private static string StripCppLineComments(string text) =>
        Regex.Replace(text.Replace("\r", ""), "//[^\n]*", "");

    private static string StripVbCommentLines(string text) =>
        Regex.Replace(text.Replace("\r", ""), "(?m)^[ \t]*'[^\n]*", "");

    private static IEnumerable<string> WrapperFiles(string root) =>
        Directory.EnumerateFiles(Path.Combine(root, "RaylibWrapper"), "*.vb");

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "VisualGameStudioEngine.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("VisualGameStudioEngine.sln not found above " + AppContext.BaseDirectory);
    }
}
