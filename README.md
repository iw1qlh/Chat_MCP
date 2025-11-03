# AI Chat Application with MCP Support

A web-based chat application built with ASP.NET Core Razor Pages that supports multiple AI providers and Model Context Protocol (MCP) servers for extended functionality.

## Features

- **Multiple AI Provider Support**
  - OpenAI (GPT-4, GPT-4 Turbo, GPT-3.5)
  - Azure OpenAI
  - Ollama (local models: Llama, Mistral, Phi3, Gemma, Qwen)

- **Model Context Protocol (MCP) Integration**
  - Connect to multiple MCP servers simultaneously
  - View available tools from connected servers
  - Automatic tool invocation during conversations

- **Real-time Streaming**
  - Stream AI responses in real-time
  - Smooth typing indicators
  - Responsive chat interface

- **Session Management**
  - Persistent chat history across sessions
  - Clear conversation history
  - Configuration persistence via cookies

## Prerequisites

- .NET 8.0 or later
- Visual Studio 2022 or VS Code
- API keys for OpenAI/Azure OpenAI (if using these providers)
- Ollama installed locally (if using Ollama models)

## Configuration

### Setting up AI Providers

#### OpenAI
1. Click the configuration button (gear icon)
2. Select an OpenAI model from the dropdown
3. Enter your OpenAI API key
4. Optionally add a system prompt

#### Azure OpenAI
1. Select an Azure OpenAI model
2. Enter your Azure OpenAI API key
3. Provide your Azure OpenAI endpoint URL
4. Optionally add a system prompt

#### Ollama
1. Ensure Ollama is running locally (`ollama serve`)
2. Select an Ollama model from the dropdown
3. Verify/update the Ollama endpoint (default: `http://localhost:11434`)
4. Optionally add a system prompt

### Adding MCP Servers

1. Click the configuration button
2. Scroll to the "MCP Servers" section
3. Enter the URL of your MCP server
4. Click the "+" button to add
5. Click "Load MCP Tools" to view available tools

Example MCP server URLs:
- `http://localhost:3000/mcp`
- `http://localhost:5216/mcp`
- `https://your-mcp-server.com/api`

Download a minimal MCP server from `https://github.com/marcominerva/McpServerAspNetCore`

## Architecture

### Backend (C#)

- **IndexModel.cs**: Main page model handling chat operations
  - `OnPostChatAsync`: Handles streaming chat responses
  - `OnPostSaveHistory`: Saves chat history after streaming completes
  - `OnGetMcpToolsAsync`: Retrieves tools from configured MCP servers
  - `OnPostClearHistory`: Clears the chat session

### Frontend (JavaScript)

- **site.js**: Client-side logic
  - Configuration management (saved in cookies)
  - Chat message handling
  - Streaming response processing
  - MCP server management
  - History persistence via separate API call

### Key Technical Details

#### Streaming Implementation

The application uses HTTP streaming to deliver AI responses in real-time:

1. Client sends a POST request to `/Index?handler=Chat`
2. Server streams the response body progressively
3. Client reads chunks using the Fetch API's ReadableStream
4. After streaming completes, a separate call saves the history

This approach avoids session conflicts by:
- Reading session data before streaming starts
- Writing session data via a separate endpoint after streaming completes

#### MCP Integration

The application connects to MCP servers using the `ModelContextProtocol.Client` package:

Tools are automatically included in chat completions when available.

## Project Structure

```
Chat_MCP/
├── Pages/
│   ├── Index.cshtml          # Main chat UI
│   └── Index.cshtml.cs       # Page model and handlers
├── wwwroot/
│   └── js/
│       └── site.js           # Client-side JavaScript
├── Program.cs                # Application configuration
└── README.md                 # This file
```

## Dependencies

- **Microsoft.Extensions.AI**: AI abstraction layer
- **Azure.AI.OpenAI**: Azure OpenAI integration
- **OpenAI**: OpenAI API client
- **OllamaSharp**: Ollama client library
- **ModelContextProtocol.Client**: MCP protocol implementation
- **Bootstrap 5.3.2**: UI framework
- **jQuery 3.7.1**: DOM manipulation and AJAX


## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## License

This project is licensed under the MIT License - see the LICENSE file for details.

## Acknowledgments

- Built with ASP.NET Core Razor Pages
- Integrates with OpenAI, Azure OpenAI, and Ollama
- Implements the Model Context Protocol (MCP) for extensibility
