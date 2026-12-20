using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using Newtonsoft.Json;

namespace EscapeFromBorderlands.Client;

// Only instantiated after com.fika.core is loaded. Fika hashes the packet's
// full type name. Keep it identical on both native targets and version the wire.
internal static class FikaTransport
{
    private static object? manager, ordered;
    private static Type? envelope, peerType, api;
    private static MethodInfo? send;
    private static FieldInfo? data;
    private static PropertyInfo? player;
    internal static bool Host
    {
        get; private set;
    }
    internal static bool Ready => manager != null && send != null && FikaCompatibility.NetworkRaid;

    internal static void Install(Assembly assembly)
    {
        Type Find(string name) => assembly.GetType("Fika.Core." + name, true)!;
        api = Find("Networking.IFikaNetworkManager");
        peerType = Find("Networking.LiteNetLib.NetPeer");
        player = peerType.GetProperty("Player") ?? throw new MissingMemberException("NetPeer.Player");
        var method = api.GetMethods().Single(m => m.Name == "SendData" && m.IsGenericMethodDefinition &&
            m.GetParameters().Length == 3 && m.GetParameters()[2].ParameterType == typeof(bool));
        ordered = Enum.Parse(method.GetParameters()[1].ParameterType, "ReliableOrdered");
        envelope = CreateEnvelope(Find("Networking.LiteNetLib.Utils.INetSerializable"));
        data = envelope.GetField("Payload");
        send = method.MakeGenericMethod(envelope);
        var subscribe = Find("Modding.FikaEventDispatcher").GetMethods().Single(m => m.Name == "SubscribeEvent" && m.IsGenericMethodDefinition);
        foreach (var name in new[] { "Created", "Destroyed" })
        {
            var type = Find("Modding.Events.FikaNetworkManager" + name + "Event");
            subscribe.MakeGenericMethod(type).Invoke(null, new object[] { Callback(name, type) });
        }
    }

    private static Delegate Callback(string name, params Type[] types)
    {
        var method = typeof(FikaTransport).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;
        return method.MakeGenericMethod(types).CreateDelegate((types.Length == 1 ? typeof(Action<>) : typeof(Action<,>)).MakeGenericType(types));
    }

    private static void Created<T>(T evt)
    {
        manager = null;
        try
        {
            var instance = typeof(T).GetProperty("Manager")!.GetValue(evt)!;
            Host = instance.GetType().Name == "FikaServer";
            var register = api!.GetMethods().Single(m => m.Name == "RegisterPacket" && m.GetGenericArguments().Length == (Host ? 2 : 1));
            var args = Host ? new[] { envelope!, peerType! } : new[] { envelope! };
            register.MakeGenericMethod(args).Invoke(instance, new object[] { Callback(Host ? nameof(FromPeer) : nameof(FromHost), args) });
            manager = instance;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError("EFB Fika registration failed: " + ex);
        }
    }

    private static void Destroyed<T>(T evt)
    {
        if (ReferenceEquals(manager, typeof(T).GetProperty("Manager")!.GetValue(evt)))
            manager = null;
    }

    private static void FromHost<T>(T packet) => Receive(packet!, null);
    private static void FromPeer<T, P>(T packet, P peer) => Receive(packet!, peer);

    private static void Receive(object packet, object? peer)
    {
        if (!Ready)
            return;
        try
        {
            if (data!.GetValue(packet) is not string json || json.Length == 0 || json.Length > 1024)
                return;
            var msg = JsonConvert.DeserializeObject<FikaMessage>(json);
            if (msg == null || !msg.Valid())
                return;
            if (Host)
            {
                // A client may speak only for the actor Fika assigned to its connection.
                if (peer == null || player!.GetValue(peer) is not Player actor || actor.ProfileId != msg.From)
                    return;
                if (!FikaSync.AcceptPeer(actor, msg))
                    return;
            }
            FikaSync.Receive(msg);
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning("EFB Fika receive failed: " + ex.Message);
        }
    }

    internal static bool Send(FikaMessage msg)
    {
        if (!Ready)
            return false;
        try
        {
            var packet = Activator.CreateInstance(envelope!);
            var json = JsonConvert.SerializeObject(msg, Formatting.None);
            if (json.Length > 1024)
                return false;
            data!.SetValue(packet, json);
            // Host performs sender checks before forwarding. Do not ask the
            // underlying client to broadcast arbitrary data automatically.
            send!.Invoke(manager, new[] { packet, ordered, (object)false });
            return true;
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning("EFB Fika send failed: " + ex.Message);
            return false;
        }
    }

    // Supply the two tiny INetSerializable methods without requiring Fika on
    // disk during a normal build or at load time in an ordinary SPT install.
    internal static Type CreateEnvelope(Type contract)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("EfbFikaWire"), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule("Wire").DefineType("EscapeFromBorderlands.RaidEventV1",
            TypeAttributes.Public | TypeAttributes.Sealed, typeof(object), new[] { contract });
        type.DefineDefaultConstructor(MethodAttributes.Public);
        var field = type.DefineField("Payload", typeof(string), FieldAttributes.Public);
        foreach (var m in contract.GetMethods())
        {
            var arg = m.GetParameters()[0].ParameterType;
            var impl = type.DefineMethod(m.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final,
                typeof(void), new[] { arg });
            var il = impl.GetILGenerator();
            if (m.Name == "Serialize")
            {
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld, field);
                il.Emit(OpCodes.Ldc_I4, 1024);
                il.Emit(OpCodes.Callvirt, arg.GetMethod("Put", new[] { typeof(string), typeof(int) })!);
            }
            else
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldc_I4, 1024);
                il.Emit(OpCodes.Callvirt, arg.GetMethod("GetString", new[] { typeof(int) })!);
                il.Emit(OpCodes.Stfld, field);
            }
            il.Emit(OpCodes.Ret);
            type.DefineMethodOverride(impl, m);
        }
        return type.CreateTypeInfo()!.AsType();
    }
}
