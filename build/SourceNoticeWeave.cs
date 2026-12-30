// Inline MSBuild task for Workspace/build/SourceNotice.props: puts [DooDesch.SourceNotice(...)] on every
// top-level type of the compiled assembly, so a decompiler shows the license notice on each type, also
// when only one type is decompiled. Compiled by RoslynCodeTaskFactory at build time; not part of any mod.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public class SourceNoticeWeave : Task
{
    [Required] public string AssemblyPath { get; set; }
    [Required] public string CecilPath { get; set; }
    // Folders of the compile references. Cecil resolves enum types there when it writes constants.
    public string[] ReferenceDirs { get; set; }
    // The compile references as files. A file named other than its assembly (S1API.Il2Cpp.MelonLoader.dll
    // holds the assembly S1API) is not found by the folder search, so a failed lookup is matched by name here.
    public string[] ReferencePaths { get; set; }
    [Output] public int Woven { get; set; }

    public override bool Execute()
    {
        // Mono.Cecil comes from Workspace/lib, not from the MSBuild directory. Loading the bytes instead of
        // the file keeps the DLL in Workspace/lib unlocked while a reused MSBuild node stays alive.
        ResolveEventHandler resolve = (sender, args) =>
            new AssemblyName(args.Name).Name == "Mono.Cecil" ? Assembly.Load(File.ReadAllBytes(CecilPath)) : null;
        AppDomain.CurrentDomain.AssemblyResolve += resolve;
        try
        {
            Woven = Weave();
            if (Woven < 0) return false;
            Log.LogMessage(MessageImportance.High, Woven == 0
                ? "[SourceNotice] " + Path.GetFileName(AssemblyPath) + ": every type already carries the notice"
                : "[SourceNotice] " + Path.GetFileName(AssemblyPath) + ": notice added to " + Woven + " types");
            return true;
        }
        catch (Exception ex)
        {
            Log.LogError("[SourceNotice] could not put the notice on the types of " + AssemblyPath + ": " + ex);
            return false;
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= resolve;
        }
    }

    // Separate method: the JIT resolves Mono.Cecil when it compiles this method, which is after the
    // resolver above is registered.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Weave()
    {
        string pdbPath = Path.ChangeExtension(AssemblyPath, ".pdb");
        string tmpDir = Path.Combine(Path.GetTempPath(), "SourceNotice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        string tmpDll = Path.Combine(tmpDir, Path.GetFileName(AssemblyPath));
        File.Copy(AssemblyPath, tmpDll);
        if (File.Exists(pdbPath)) File.Copy(pdbPath, Path.ChangeExtension(tmpDll, ".pdb"));

        try
        {
            var resolver = new Mono.Cecil.DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(AssemblyPath));
            foreach (var dir in (ReferenceDirs ?? new string[0]).Where(d => !string.IsNullOrEmpty(d)).Distinct(StringComparer.OrdinalIgnoreCase))
                resolver.AddSearchDirectory(dir.TrimEnd('\\', '/'));
            Dictionary<string, string> byName = null;
            resolver.ResolveFailure += (sender, reference) =>
            {
                if (byName == null) byName = ReferencesByName();
                string file;
                if (!byName.TryGetValue(reference.Name, out file))
                {
                    Log.LogMessage(MessageImportance.Low, "[SourceNotice] no reference file for assembly " + reference.FullName);
                    return null;
                }
                Log.LogMessage(MessageImportance.Low, "[SourceNotice] assembly " + reference.Name + " resolved by name: " + file);
                return Mono.Cecil.AssemblyDefinition.ReadAssembly(file, new Mono.Cecil.ReaderParameters { AssemblyResolver = resolver });
            };
            var readerParams = new Mono.Cecil.ReaderParameters
            {
                AssemblyResolver = resolver,
                ReadSymbols = true,
                SymbolReaderProvider = new Mono.Cecil.Cil.DefaultSymbolReaderProvider(false),
            };
            using (resolver)
            using (var module = Mono.Cecil.ModuleDefinition.ReadModule(tmpDll, readerParams))
            {
                var attrType = module.GetType("DooDesch.SourceNoticeAttribute");
                var noticeType = module.GetType("DooDesch.SourceNotice");
                if (attrType == null || noticeType == null)
                {
                    Log.LogError("[SourceNotice] " + Path.GetFileName(AssemblyPath) + " has no DooDesch.SourceNotice types - SourceNotice.g.cs was not compiled in.");
                    return -1;
                }
                var ctor = attrType.Methods.FirstOrDefault(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1);
                var shortField = noticeType.Fields.FirstOrDefault(f => f.Name == "Short");
                if (ctor == null || shortField == null || !(shortField.Constant is string notice))
                {
                    Log.LogError("[SourceNotice] DooDesch.SourceNotice in " + Path.GetFileName(AssemblyPath) + " lacks the constructor or the Short constant.");
                    return -1;
                }

                int added = 0;
                foreach (var type in module.Types)
                {
                    if (type.Name == "<Module>" || type.Name.StartsWith("<") || type == attrType) continue;
                    if (type.CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute")) continue;
                    if (type.CustomAttributes.Any(a => a.AttributeType.FullName == attrType.FullName)) continue;

                    var attr = new Mono.Cecil.CustomAttribute(ctor);
                    attr.ConstructorArguments.Add(new Mono.Cecil.CustomAttributeArgument(module.TypeSystem.String, notice));
                    type.CustomAttributes.Add(attr);
                    added++;
                }

                if (added == 0) return 0;

                var writerParams = new Mono.Cecil.WriterParameters { DeterministicMvid = true };
                if (module.HasSymbols && module.SymbolReader != null)
                {
                    writerParams.WriteSymbols = true;
                    writerParams.SymbolWriterProvider = module.SymbolReader.GetWriterProvider();
                }
                module.Write(AssemblyPath, writerParams);
                return added;
            }
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); }
            catch (Exception ex) { Log.LogWarning("[SourceNotice] could not delete " + tmpDir + ": " + ex.Message); }
        }
    }

    // Assembly name -> file of every compile reference. Built on the first failed lookup only, because it
    // opens each reference file.
    private Dictionary<string, string> ReferencesByName()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in (ReferencePaths ?? new string[0]).Where(p => !string.IsNullOrEmpty(p) && File.Exists(p)))
        {
            try
            {
                var name = AssemblyName.GetAssemblyName(path).Name;
                if (!map.ContainsKey(name)) map[name] = path;
            }
            catch (Exception ex)
            {
                Log.LogMessage(MessageImportance.Low, "[SourceNotice] " + path + " has no readable assembly name: " + ex.Message);
            }
        }
        return map;
    }
}
