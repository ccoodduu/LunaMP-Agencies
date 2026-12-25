using LmpCommon.Voice;
using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Security.Cryptography;

// Changes Concentus so that somebody else can give it the arrays that it needs for the time of one call. In C these are on the stack; in C#
// they were up to 4 MB of garbage per second for a player who talks.
//
//     dotnet run -c Release --project tools/concentus -- <original Concentus.dll> External/Dependencies/Concentus/Concentus.dll
//
// The original is lib/net452/Concentus.dll of https://www.nuget.org/packages/Concentus/2.2.3. First it plays minutes of sound through both and
// compares every byte. The new library is only written when all is the same.
internal static class Program
{
    private const string Original = "6c9ca4bd3603babf1fbc7122ca0b64e2e6109ca4538a95f68f69f72aefe366f7"; // SHA-256
    private const string Scratch = "Scratch";

    // These keep the arrays that they make. The others are finished with them at the end of a call: apart from constructors no method
    // stores an array in a field, except tables that never change.
    private static readonly string[] Keep = { "Reset", "PartialReset", "ResetState", "InitTwoDimensionalArray", "InitThreeDimensionalArray" };
    private static readonly string[] KeepTypes = { "SpeexResampler", "NativePlatformUtils", "NativeOpusEncoder", "NativeOpusDecoder" };

    // Made anew in every call, so their arrays are only for the call, too. The ones of the encoder itself are made with the encoder, outside of a call.
    private static readonly string[] OnlyForACall = { "SilkEncoderControl", "SilkDecoderControl", "SilkNSQState", "NSQ_del_dec_struct", "silk_pe_stage3_vals" };

    private static void Main(string[] args)
    {
        if (!Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))).Equals(Original, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("this is another Concentus.dll, so look again which methods keep their arrays");

        var module = ModuleDefinition.ReadModule(args[0]);
        var changed = Change(module);
        module.Assembly.Name.PublicKey = Array.Empty<byte>(); // the signature does not fit any more
        module.Attributes &= ~ModuleAttributes.StrongNameSigned;
        Console.WriteLine($"{changed} places");
        var unproven = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dll");
        try
        {
            module.Write(unproven);
            Compare(args[0], unproven);
            File.Copy(unproven, args[1], true);
        }
        finally
        {
            File.Delete(unproven);
        }
    }

    private static int Change(ModuleDefinition module)
    {
        var scratch = new TypeDefinition("Concentus", Scratch, TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.Class,
            module.TypeSystem.Object);
        var changed = 0;
        foreach (var method in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && UsesArraysForOneCall(m)).ToList())
        {
            var il = method.Body.GetILProcessor();
            foreach (var make in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Newarr && ((TypeReference)i.Operand).IsPrimitive).ToList())
            {
                make.OpCode = OpCodes.Call;
                make.Operand = Giver(module, scratch, (TypeReference)make.Operand);
                changed++;
            }

            foreach (var make in method.Body.Instructions.Where(i => i.Operand is GenericInstanceMethod { Name: "InitTwoDimensionalArray" }).ToList())
            {
                make.Operand = GiverOfRows(module, scratch, ((GenericInstanceMethod)make.Operand).GenericArguments[0]);
                changed++;
            }
        }

        module.Types.Add(scratch);
        return changed;
    }

    private static bool UsesArraysForOneCall(MethodDefinition method)
    {
        for (var type = method.DeclaringType; type != null; type = type.DeclaringType)
            if (KeepTypes.Contains(type.Name)) return false;
        return method.IsConstructor ? !method.IsStatic && OnlyForACall.Contains(method.DeclaringType.Name) : !Keep.Contains(method.Name);
    }

    /// <summary>
    /// public static Func&lt;int, T[]&gt; T; internal static T[] New(int length) => T == null ? new T[length] : T(length);
    /// </summary>
    private static MethodReference Giver(ModuleDefinition module, TypeDefinition scratch, TypeReference element)
    {
        var known = scratch.Methods.FirstOrDefault(m => m.Name == "New" + element.Name);
        if (known != null) return known;

        var array = new ArrayType(element);
        var function = new TypeReference("System", "Func`2", module, module.TypeSystem.CoreLibrary);
        function.GenericParameters.Add(new GenericParameter("T", function));
        function.GenericParameters.Add(new GenericParameter("TResult", function));
        var gives = new GenericInstanceType(function) { GenericArguments = { module.TypeSystem.Int32, array } };
        var field = new FieldDefinition(element.Name, FieldAttributes.Public | FieldAttributes.Static, gives);
        scratch.Fields.Add(field);
        var invoke = new MethodReference("Invoke", function.GenericParameters[1], gives) { HasThis = true };
        invoke.Parameters.Add(new ParameterDefinition(function.GenericParameters[0]));

        var method = new MethodDefinition("New" + element.Name, MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, array);
        method.Parameters.Add(new ParameterDefinition("length", ParameterAttributes.None, module.TypeSystem.Int32));
        var il = method.Body.GetILProcessor();
        var makes = il.Create(OpCodes.Pop);
        il.Emit(OpCodes.Ldsfld, field);
        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Brfalse, makes);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Callvirt, invoke);
        il.Emit(OpCodes.Ret);
        il.Append(makes);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Newarr, element);
        il.Emit(OpCodes.Ret);
        scratch.Methods.Add(method);
        return method;
    }

    /// <summary>
    /// internal static T[][] Rows(int rows, int length) { var all = new T[rows][]; while (--rows >= 0) all[rows] = New(length); return all; }
    /// </summary>
    private static MethodReference GiverOfRows(ModuleDefinition module, TypeDefinition scratch, TypeReference element)
    {
        var known = scratch.Methods.FirstOrDefault(m => m.Name == "Rows" + element.Name);
        if (known != null) return known;

        var row = new ArrayType(element);
        var method = new MethodDefinition("Rows" + element.Name, MethodAttributes.Assembly | MethodAttributes.Static | MethodAttributes.HideBySig, new ArrayType(row));
        method.Parameters.Add(new ParameterDefinition("rows", ParameterAttributes.None, module.TypeSystem.Int32));
        method.Parameters.Add(new ParameterDefinition("length", ParameterAttributes.None, module.TypeSystem.Int32));
        method.Body.InitLocals = true;
        method.Body.Variables.Add(new VariableDefinition(method.ReturnType));
        var il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Newarr, row);
        il.Emit(OpCodes.Stloc_0);
        var next = il.Create(OpCodes.Ldarg_0);
        var fills = il.Create(OpCodes.Ldloc_0);
        il.Append(next);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Dup);
        il.Emit(OpCodes.Starg_S, method.Parameters[0]);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Bge, fills);
        il.Emit(OpCodes.Ldloc_0);
        il.Emit(OpCodes.Ret);
        il.Append(fills);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, Giver(module, scratch, element));
        il.Emit(OpCodes.Stelem_Ref);
        il.Emit(OpCodes.Br, next);
        scratch.Methods.Add(method);
        return method;
    }

    /// <summary>One of the two libraries. They have the same name, so each is alone in its context.</summary>
    private sealed class Codec
    {
        private delegate int Encode(ReadOnlySpan<float> samples, int count, Span<byte> bytes, int most);
        private delegate int Decode(ReadOnlySpan<byte> bytes, Span<float> samples, int count, bool repair);

        private readonly Encode _encode;
        private readonly Decode _decode;
        private readonly bool _scratch;
        public long Garbage { get; private set; }

        public Codec(string file, int bitRate, int effort, int application, bool scratch)
        {
            var assembly = new AssemblyLoadContext(file).LoadFromAssemblyPath(Path.GetFullPath(file));
            var encoder = assembly.GetType("Concentus.Structs.OpusEncoder", true);
            var use = Enum.ToObject(assembly.GetType("Concentus.Enums.OpusApplication", true), application);
            var made = Activator.CreateInstance(encoder, 48000, 1, use);
            encoder.GetProperty("Bitrate").SetValue(made, bitRate);
            encoder.GetProperty("Complexity").SetValue(made, effort);
            encoder.GetProperty("UseVBR").SetValue(made, true);
            var decoder = assembly.GetType("Concentus.Structs.OpusDecoder", true);
            _encode = encoder.GetMethod("Encode", typeof(Encode).GetMethod("Invoke").GetParameters().Select(p => p.ParameterType).ToArray()).CreateDelegate<Encode>(made);
            _decode = decoder.GetMethod("Decode", typeof(Decode).GetMethod("Invoke").GetParameters().Select(p => p.ParameterType).ToArray())
                .CreateDelegate<Decode>(Activator.CreateInstance(decoder, 48000, 1));
            _scratch = scratch;
            if (!scratch) return;
            foreach (var field in assembly.GetType("Concentus." + Scratch, true).GetFields())
                field.SetValue(null, typeof(ScratchArrays).GetMethod(nameof(ScratchArrays.New)).MakeGenericMethod(field.FieldType.GetGenericArguments()[1].GetElementType())
                    .CreateDelegate(field.FieldType));
        }

        public byte[] Say(float[] samples) => Do(() =>
        {
            var bytes = new byte[1000];
            return bytes.AsSpan(0, _encode(samples, samples.Length, bytes, bytes.Length)).ToArray();
        });

        public float[] Hear(byte[] frame) => Do(() =>
        {
            var samples = new float[960];
            try { return _decode(frame, samples, samples.Length, false) == samples.Length ? samples : Array.Empty<float>(); }
            catch (Exception) { return Array.Empty<float>(); } // a frame that is not from a codec
        });

        private T Do<T>(Func<T> call)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            if (_scratch) ScratchArrays.Begin();
            try { return call(); }
            finally
            {
                if (_scratch) ScratchArrays.End();
                Garbage += GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }
    }

    private static void Compare(string original, string changed)
    {
        const int voice = 2048, audio = 2049, lowDelay = 2051;
        const int seconds = 60;
        foreach (var application in new[] { voice, audio, lowDelay })
            foreach (var bitRate in new[] { 8000, 16000, 24000, 64000 })
                foreach (var effort in new[] { 0, 5, 10 })
                {
                    Codec one = new(original, bitRate, effort, application, false), other = new(changed, bitRate, effort, application, true);
                    var random = new Random(bitRate + effort);
                    var samples = new float[960];
                    double phase = 0;
                    for (var frame = 0; frame < seconds * 50; frame++)
                    {
                        var kind = frame / 100 % 5; // silence, voice, noise, loud noise, a tone
                        for (var i = 0; i < samples.Length; i++)
                        {
                            phase += (120 + 40 * Math.Sin(frame / 7.0)) / 48000;
                            var hum = Enumerable.Range(1, 6).Sum(h => Math.Sin(2 * Math.PI * h * phase) / h) * 0.2 * Math.Max(0, Math.Sin(frame / 9.0));
                            var noise = random.NextDouble() * 2 - 1;
                            samples[i] = (float)(kind switch { 0 => 0, 1 => hum + noise * 0.01, 2 => noise * 0.05, 3 => noise, _ => Math.Sin(2 * Math.PI * 7 * phase) * 0.5 });
                        }

                        var said = one.Say(samples);
                        if (!said.SequenceEqual(other.Say(samples))) throw new InvalidOperationException($"another frame {frame} at {bitRate}, effort {effort}, {application}");
                        if (random.Next(20) == 0) random.NextBytes(said); // lost and damaged frames, too
                        if (random.Next(20) == 0) said = Array.Empty<byte>();
                        if (!one.Hear(said).SequenceEqual(other.Hear(said))) throw new InvalidOperationException($"another sound {frame} at {bitRate}, effort {effort}, {application}");
                    }

                    Console.WriteLine($"{application} {bitRate / 1000} kbit/s, effort {effort}: the same, garbage per frame {one.Garbage / 1024 / 50 / seconds} KB, now {other.Garbage / 1024.0 / 50 / seconds:F1} KB");
                }
    }
}
