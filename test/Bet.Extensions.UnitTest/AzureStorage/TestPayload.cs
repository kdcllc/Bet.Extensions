namespace Bet.Extensions.UnitTest.AzureStorage
{
    /// <summary>
    /// Test payload used by the queue and blob tests.
    /// </summary>
    public class TestPayload
    {
        public string Name { get; set; } = string.Empty;

        public int Count { get; set; }
    }
}
