using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;

namespace Satellite.Client
{
    // SPT 5.0: the game's methods whose machine code is shared with other methods, so they're never looked in on.
    //
    // The IL2CPP build's linker folds methods with the same machine code (empty ones, "return true", small wrappers)
    // into one function. A Harmony patch on one of them is a patch on all of them, and Satellite's postfix would then
    // run for game code it knows nothing of, with arguments of other types: SAIN's port crashed the game at start that
    // way (two empty methods it patched were the one shared empty function Odin's serializer uses too).
    //
    // Every method of every class the game has is gone through once, through IL2CPP's own API (no class is set up by
    // it, so none of the game's static constructors run), and the methods at each target's address counted.
    // (After SAIN's PatchDiagnostics.)
    internal static class Folded
    {
        // the targets that share their code with another method; a target that isn't the game's (another mod's, which
        // is plain .NET) is never among them
        internal static HashSet<MethodBase> Shared(ICollection<MethodBase> targets, out string said)
        {
            var shared = new HashSet<MethodBase>();
            said = "";
            var clock = Stopwatch.StartNew();
            var byPointer = new Dictionary<long, List<(MethodBase Method, IntPtr Info)>>();
            foreach (var target in targets)
            {
                try
                {
                    var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(target);
                    var info = field != null ? (IntPtr)field.GetValue(null) : IntPtr.Zero;
                    if (info == IntPtr.Zero)
                    {
                        continue;
                    }

                    // (an Il2CppMethodInfo starts with the pointer to its code)
                    var pointer = Marshal.ReadIntPtr(info).ToInt64();
                    if (pointer == 0)
                    {
                        continue;
                    }

                    if (!byPointer.TryGetValue(pointer, out var list))
                    {
                        byPointer[pointer] = list = new List<(MethodBase, IntPtr)>();
                    }

                    list.Add((target, info));
                }
                catch (Exception)
                {
                    // not the game's: nothing to fold
                }
            }

            if (byPointer.Count == 0)
            {
                return shared;
            }

            var names = new List<string>();
            unsafe
            {
                uint count = 0;
                var assemblies = IL2CPP.il2cpp_domain_get_assemblies(IL2CPP.il2cpp_domain_get(), ref count);
                for (uint a = 0; a < count; a++)
                {
                    var image = IL2CPP.il2cpp_assembly_get_image(assemblies[a]);
                    var classes = IL2CPP.il2cpp_image_get_class_count(image);
                    for (uint c = 0; c < classes; c++)
                    {
                        var klass = IL2CPP.il2cpp_image_get_class(image, c);
                        if (klass == IntPtr.Zero)
                        {
                            continue;
                        }

                        var iter = IntPtr.Zero;
                        IntPtr method;
                        while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                        {
                            var pointer = Marshal.ReadIntPtr(method).ToInt64();
                            if (pointer == 0 || !byPointer.TryGetValue(pointer, out var hits))
                            {
                                continue;
                            }

                            foreach (var hit in hits)
                            {
                                if (method == hit.Info || !shared.Add(hit.Method))
                                {
                                    continue;
                                }

                                var other = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(klass)) + "." + Marshal.PtrToStringAnsi(IL2CPP.il2cpp_method_get_name(method));
                                names.Add(hit.Method.DeclaringType?.Name + "." + hit.Method.Name + " (shares its code with " + other + ")");
                            }
                        }
                    }
                }
            }

            said = $"{string.Join(", ", names)}; looked in {clock.ElapsedMilliseconds} ms";
            return shared;
        }
    }
}
