// Dispatch entry extracted from pinned DSharp output. The existing subscriber
// fixture in this namespace supplies the nominal Request type.
#nullable disable
namespace DSharp.SpecializedExecutionFixture;

internal static class GeneratedPublicationEntry
{
    private static readonly global::DSharp.Runtime.MessageContract<__DSharp_Record_0> __dsharp_message_contract_0 = new("SpecializedGenerated.Request");

    public static global::System.Threading.Tasks.Task<global::DSharp.Runtime.PublicationReceipt> @publish(global::DSharp.Runtime.IActorDispatcher __dsharp_dispatcher, __DSharp_Record_0 __arg0) => @__dsharp_module_symbol_2(__dsharp_dispatcher, __arg0);

    public static async global::System.Threading.Tasks.Task<global::DSharp.Runtime.PublicationReceipt> @__dsharp_module_symbol_2(global::DSharp.Runtime.IActorDispatcher __dsharp_dispatcher, __DSharp_Record_0 __dsharp_param_0)
    {
        await global::System.Threading.Tasks.Task.CompletedTask;
        checked
        {
            return (await (__dsharp_dispatcher.Publish<__DSharp_Record_0>(__dsharp_message_contract_0, __dsharp_param_0)));
        }
    }
}
