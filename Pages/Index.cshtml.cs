using Azure;
using Azure.AI.OpenAI;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using OpenAI.Chat;
using OllamaSharp;
using System.Text;
using System.Text.Json;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace AIChatApp.Pages;

public class IndexModel : PageModel
{
    private const string SessionKeyHistory = "ChatHistory";

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostChatAsync([FromBody] ChatRequest request)
    {
        try
        {
            // Get or create chat history
            var history = GetChatHistory();

            // Add user message to history
            history.Add(new ChatMessage(ChatRole.User, request.Message));

            // Create chat client based on configuration
            IChatClient chatClient = CreateChatClient(request.Config);

            // Add system prompt if provided
            var messages = new List<ChatMessage>();
            if (!string.IsNullOrEmpty(request.Config.SystemPrompt))
            {
                messages.Add(new ChatMessage(ChatRole.System, request.Config.SystemPrompt));
            }
            messages.AddRange(history);

            var options = new ChatOptions {
                MaxOutputTokens = 1000
            };

            // Connect to all MCP servers and collect tools
            var allTools = new List<AITool>();
            if (request.Config.McpServers.Any())
            {
                foreach (var mcpServer in request.Config.McpServers)
                {
                    try
                    {
                        IClientTransport clientTransport = new HttpClientTransport(new() {
                            Endpoint = new Uri(mcpServer)
                        });
                        var mcpClient = await McpClient.CreateAsync(clientTransport);
                        var tools = await mcpClient.ListToolsAsync();

                        foreach (var tool in tools)
                        {
                            Console.WriteLine($"Connected to {mcpServer} with tool: {tool.Name}");
                            allTools.Add(tool);
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error connecting to MCP server {mcpServer}: {ex.Message}");
                    }
                }

                if (allTools.Any())
                {
                    options = new ChatOptions {
                        MaxOutputTokens = 1000,
                        Tools = [.. allTools]
                    };
                }
            }

            var responseBuilder = new StringBuilder();

            // Setup streaming response - IMPORTANTE: fare questo DOPO aver letto la sessione
            Response.ContentType = "text/plain; charset=utf-8";
            Response.Headers.Append("Cache-Control", "no-cache");
            Response.Headers.Append("X-Accel-Buffering", "no");

            // Stream the response
            await foreach (var update in chatClient.GetStreamingResponseAsync(messages, options))
            {
                if (!string.IsNullOrEmpty(update.Text))
                {
                    responseBuilder.Append(update.Text);
                    var bytes = Encoding.UTF8.GetBytes(update.Text);
                    await Response.Body.WriteAsync(bytes);
                    await Response.Body.FlushAsync();
                }
            }

            // Note: La cronologia viene salvata tramite una chiamata separata dal client
            // dopo il completamento dello streaming, usando l'endpoint OnPostSaveHistoryAsync

            return new Microsoft.AspNetCore.Mvc.EmptyResult();
        }
        catch (Exception ex)
        {
            var errorMessage = $"Errore: {ex.Message}";
            var bytes = Encoding.UTF8.GetBytes(errorMessage);
            await Response.Body.WriteAsync(bytes);
            await Response.Body.FlushAsync();
            return new Microsoft.AspNetCore.Mvc.EmptyResult();
        }
    }

    public async Task<IActionResult> OnGetMcpToolsAsync([FromQuery] string servers)
    {
        try
        {
            var serverList = JsonSerializer.Deserialize<List<string>>(servers) ?? new List<string>();
            var allTools = new List<object>();

            foreach (var mcpServer in serverList)
            {
                try
                {
                    IClientTransport clientTransport = new HttpClientTransport(new() {
                        Endpoint = new Uri(mcpServer)
                    });
                    var mcpClient = await McpClient.CreateAsync(clientTransport);
                    var tools = await mcpClient.ListToolsAsync();

                    foreach (var tool in tools)
                    {
                        allTools.Add(new {
                            server = mcpServer,
                            name = tool.Name,
                            description = tool.Description ?? "No description"
                        });
                    }
                }
                catch (Exception ex)
                {
                    allTools.Add(new {
                        server = mcpServer,
                        name = "Error",
                        description = ex.Message
                    });
                }
            }

            return new JsonResult(allTools);
        }
        catch (Exception ex)
        {
            return new JsonResult(new { error = ex.Message });
        }
    }

    public IActionResult OnPostClearHistory()
    {
        HttpContext.Session.Remove(SessionKeyHistory);
        return new JsonResult(new { success = true });
    }

    public IActionResult OnPostSaveHistory([FromBody] SaveHistoryRequest request)
    {
        try
        {
            // Get current history
            var history = GetChatHistory();

            // Add user and assistant messages if provided
            if (!string.IsNullOrEmpty(request.UserMessage))
            {
                history.Add(new ChatMessage(ChatRole.User, request.UserMessage));
            }

            if (!string.IsNullOrEmpty(request.AssistantMessage))
            {
                history.Add(new ChatMessage(ChatRole.Assistant, request.AssistantMessage));
            }

            // Save updated history
            SaveChatHistory(history);

            return new JsonResult(new { success = true });
        }
        catch (Exception ex)
        {
            return new JsonResult(new { success = false, error = ex.Message });
        }
    }

    private IChatClient CreateChatClient(ChatConfig config)
    {
        var parts = config.Model.Split('|');
        var modelName = parts[0];
        var provider = parts.Length > 1 ? parts[1] : "openai";

        return provider.ToLower() switch {
            "openai" => CreateOpenAIClient(modelName, config.ApiKey),
            "ollama" => CreateOllamaClient(modelName, config.OllamaEndpoint ?? "http://localhost:11434"),
            "azureopenai" => CreateAzureOpenAIClient(modelName, config.ApiKey, config.AzureEndpoint),
            _ => throw new ArgumentException($"Provider non supportato: {provider}")
        };
    }

    private IChatClient CreateOpenAIClient(string modelName, string apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("API Key richiesta per OpenAI");

        var client = new ChatClient(modelName, apiKey).AsIChatClient()
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();

        return client;
    }

    private IChatClient CreateOllamaClient(string modelName, string endpoint)
    {
        var uri = new Uri(endpoint);
        var ollamaClient = new OllamaApiClient(uri, modelName);

        return ollamaClient.AsChatClient()
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();
    }

    private IChatClient CreateAzureOpenAIClient(string modelName, string apiKey, string? endpoint)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("API Key richiesta per Azure OpenAI");

        if (string.IsNullOrEmpty(endpoint))
            throw new ArgumentException("Endpoint richiesto per Azure OpenAI");

        var azureClient = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));

        return azureClient.GetChatClient(modelName).AsIChatClient()
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();
    }

    private List<ChatMessage> GetChatHistory()
    {
        var json = HttpContext.Session.GetString(SessionKeyHistory);
        if (string.IsNullOrEmpty(json))
            return new List<ChatMessage>();

        try
        {
            var history = JsonSerializer.Deserialize<List<SerializableChatMessage>>(json);
            return history?.Select(m => new ChatMessage(
                m.Role == "user" ? ChatRole.User :
                m.Role == "assistant" ? ChatRole.Assistant :
                ChatRole.System,
                m.Content)).ToList() ?? new List<ChatMessage>();
        }
        catch
        {
            return new List<ChatMessage>();
        }
    }

    private void SaveChatHistory(List<ChatMessage> history)
    {
        var serializableHistory = history.Select(m => new SerializableChatMessage {
            Role = m.Role.Value,
            Content = m.Text ?? string.Empty
        }).ToList();

        var json = JsonSerializer.Serialize(serializableHistory);
        HttpContext.Session.SetString(SessionKeyHistory, json);
    }
}

public class ChatRequest
{
    public string Message { get; set; } = string.Empty;
    public ChatConfig Config { get; set; } = new();
}

public class ChatConfig
{
    public string Model { get; set; } = "gpt-4o-mini|openai";
    public string ApiKey { get; set; } = string.Empty;
    public string SystemPrompt { get; set; } = string.Empty;
    public string? AzureEndpoint { get; set; }
    public string? OllamaEndpoint { get; set; }
    public List<string> McpServers { get; set; } = new();
}

public class SerializableChatMessage
{
    public string Role { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public class SaveHistoryRequest
{
    public string UserMessage { get; set; } = string.Empty;
    public string AssistantMessage { get; set; } = string.Empty;
}

// OllamaSharp client wrapper
public class OllamaApiClient
{
    private readonly OllamaSharp.OllamaApiClient _client;
    private readonly string _modelName;

    public OllamaApiClient(Uri baseUri, string modelName)
    {
        _client = new OllamaSharp.OllamaApiClient(baseUri);
        _modelName = modelName;
        _client.SelectedModel = modelName;
    }

    public IChatClient AsChatClient()
    {
        return _client;
    }

}