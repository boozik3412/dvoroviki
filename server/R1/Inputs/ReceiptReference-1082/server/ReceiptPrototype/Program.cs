using System;
using System.Threading.Tasks;

namespace Dvoroviki.ReceiptPrototype
{
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            try
            {
                PrototypeProcessConfiguration process = PrototypeProcessConfiguration.Parse(args);
                await using RunningPrototypeServer server = await PrototypeServer.StartAsync(process.Options);
                Console.WriteLine("INTERNAL ReceiptPrototype listening on " + server.BaseAddress);
                string schemaVersion = process.Mode == PrototypeProcessMode.InMemory ? "not_applicable" : "2";
                Console.WriteLine("mode=" + process.ModeLabel + " schema_version=" + schemaVersion +
                    " INTERNAL synthetic fixtures only.");
                await server.WaitForShutdownAsync();
                return 0;
            }
            catch
            {
                Console.Error.WriteLine("ReceiptPrototype startup failed.");
                return 2;
            }
        }
    }
}
