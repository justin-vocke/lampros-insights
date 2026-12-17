namespace LamprosInsights.Infrastructure.AI.OpenAI
{
    public class OpenAIOptions
    {
        public const string SectionName = "OpenAI";

        /// <summary>OpenAI API key. Required; supply via user secrets, environment or a local settings file.</summary>
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>Chat model used for SQL generation.</summary>
        public string Model { get; set; } = "gpt-4.1-mini";
    }
}
