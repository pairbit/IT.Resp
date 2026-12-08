using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using RESPite;
using RESPite.Messages;

namespace StackExchange.Redis;

/// <summary>
/// The scripts commands.
/// </summary>
/// <remarks>
/// <para>
/// <b>Empty here, and that is the point.</b> A group is its own files sharing one name:
/// <c>Scripts.cs</c> holds the group type and the accessor that reaches it, <c>Scripts.Methods.cs</c>
/// the commands. Declaring the partial here is what makes the file named after the group the one to
/// open first.
/// </para>
/// <para>
/// <b>The accessor cannot live in this class</b> - a member named <c>Scripts</c> inside a class named
/// <c>Scripts</c> is <c>CS0542</c> - so it hangs off <see cref="RespDatabaseExtensions"/>, which every
/// group contributes its own accessor to.
/// </para>
/// </remarks>
// RS0026 warns about overloads carrying optional parameters, because adding one later can make an
// existing call ambiguous. That cannot arise here: every member of this class is an extension method on
// one group type, so two members sharing a name are always candidates for the same call - and within the
// group they differ in a parameter that has NO default. Per group, that claim is about a dozen methods
// with one receiver rather than about every command in the library at once.
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple overloads with optional parameters", Justification = "Extension members on one group type, differing in a non-defaulted parameter; see the comment above")]
public static partial class Scripts
{
}

public readonly struct RespScripts
{
    /// <summary>Group the scripting commands of a context.</summary>
    /// <param name="context">The context to send through.</param>
    public RespScripts(RespContext context) => Context = context;

    /// <summary>The context these commands are sent through.</summary>
    /// <remarks>
    /// <b>An internal field, not a public property.</b> A group is a context plus a name, and the name is
    /// the whole point: handing the bare <see cref="RespContext"/> back out would undo it, the same way a
    /// public <c>Raw</c> did on the typed contexts. Inside the assembly it stays a plain field, so every
    /// command method reads exactly as it did.
    /// </remarks>
    internal readonly RespContext Context;
}

public static partial class RespDatabaseExtensions
{
    extension<TTarget>(TTarget target) where TTarget : IRespKeyspaceTarget
    {
        /// <summary>The scripting commands.</summary>
        public RespScripts Scripts => new(target.Context.Raw);
    }
}

public static partial class RespServerExtensions
{
    extension<TTarget>(TTarget target) where TTarget : IRespServerTarget
    {
        /// <summary>
        /// The scripting commands of this server.
        /// </summary>
        /// <remarks>
        /// A script cache belongs to one node, so the commands that manage it - <c>SCRIPT FLUSH</c> and
        /// its neighbours - are asked of a server rather than of a database.
        /// </remarks>
        public RespScripts Scripts => new(target.Context.Raw);
    }
}
