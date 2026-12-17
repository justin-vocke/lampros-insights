using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Application.Features.Analytics.Exceptions;
using System.ClientModel;
using Microsoft.Extensions.Options;
using OpenAI.Chat;

namespace LamprosInsights.Infrastructure.AI.OpenAI
{
    public class OpenAIProvider : IAIProvider
    {
        private readonly ChatClient _chatClient;

        public OpenAIProvider(
            IOptions<OpenAIOptions> options)
        {
            var value = options.Value;

            if (string.IsNullOrWhiteSpace(value.ApiKey))
            {
                throw new InvalidOperationException(
                    "OpenAI API key not configured (OpenAI:ApiKey).");
            }

            if (string.IsNullOrWhiteSpace(value.Model))
            {
                throw new InvalidOperationException(
                    "OpenAI model not configured (OpenAI:Model).");
            }

            _chatClient = new ChatClient(
                model: value.Model,
                apiKey: value.ApiKey);
        }

        public async Task<string> GenerateSqlAsync(
            string prompt,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var completion = await _chatClient.CompleteChatAsync(
                    [
                        new UserChatMessage(prompt)
                    ],
                    cancellationToken: cancellationToken);

                return completion.Value.Content[0].Text;
            }
            catch (ClientResultException ex)
            {
                throw new AIProviderException(ex.Status, ex);
            }
        }
    }
}
