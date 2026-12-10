using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WitnessBuild;

/// <summary>
/// Lightweight AI agent powered by LLM APIs (Ollama / OpenAI / Azure OpenAI / AWS Bedrock).
/// Uses raw <see cref="HttpClient"/> — zero NuGet packages.
/// All methods are best-effort: returns null on failure so the caller can fall back.
/// </summary>
internal sealed class AiService : IDisposable
{
    // ── Provider enum ──────────────────────────────────────────────────────

    public enum Provider { None, Ollama, OpenAI, AzureOpenAI, AwsBedrock, GitHubCopilot }

    // ── Configuration ──────────────────────────────────────────────────────

    public sealed class AiConfig
    {
        public Provider Provider { get; init; } = Provider.None;
        /// <summary>Endpoint URL. Ollama: http://localhost:11434, OpenAI: https://api.openai.com, Azure: https://{resource}.openai.azure.com</summary>
        public string Endpoint { get; init; } = "http://localhost:11434";
        /// <summary>Model name. Ollama: phi3:medium, OpenAI: gpt-4o-mini, Azure: deployment name, Bedrock: anthropic.claude-3-5-sonnet-20241022-v2:0</summary>
        public string Model { get; init; } = "phi3:medium";
        /// <summary>API key (OpenAI / Azure OpenAI only)</summary>
        public string ApiKey { get; init; } = "";
        /// <summary>Azure OpenAI API version</summary>
        public string AzureApiVersion { get; init; } = "2024-02-01";
        /// <summary>Request timeout</summary>
        public int TimeoutSeconds { get; init; } = 60;
        /// <summary>AWS region for Bedrock (e.g. us-east-1)</summary>
        public string AwsRegion { get; init; } = "us-east-1";
        /// <summary>AWS access key ID</summary>
        public string AwsAccessKey { get; init; } = "";
        /// <summary>AWS secret access key</summary>
        public string AwsSecretKey { get; init; } = "";
    }

    // ── Fields ─────────────────────────────────────────────────────────────

    private readonly HttpClient _http;
    private readonly AiConfig _config;
    private bool _disposed;

    public bool IsEnabled => _config.Provider != Provider.None;

    /// <summary>Last error message captured by ChatAsync (HTTP status, exception, etc.). Empty when no error.</summary>
    public string LastError { get; private set; } = "";

    // ── Constructor ────────────────────────────────────────────────────────

    public AiService(AiConfig config)
    {
        _config = config;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds) };

        if (config.Provider == Provider.OpenAI)
            _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {config.ApiKey}");
        else if (config.Provider == Provider.AzureOpenAI)
            _http.DefaultRequestHeaders.Add("api-key", config.ApiKey);
        else if (config.Provider == Provider.GitHubCopilot)
            _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {config.ApiKey}");
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Core: Chat Completion
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Sends a chat completion request and returns the assistant's response text.
    /// Returns null on any failure (timeout, network, parse error).
    /// </summary>
    public async Task<string?> ChatAsync(string systemPrompt, string userMessage)
    {
        LastError = "";
        if (!IsEnabled) { LastError = "AI provider is set to None"; return null; }

        try
        {
            if (_config.Provider == Provider.AwsBedrock)
                return await ChatBedrockAsync(systemPrompt, userMessage);

            var (url, body) = BuildRequest(systemPrompt, userMessage);
            var content = new StringContent(body, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(url, content);
            var json = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                var snippet = json.Length > 400 ? json.Substring(0, 400) + "…" : json;
                LastError = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase} from {_config.Provider} — {snippet}";
                Console.WriteLine($"[AI] {LastError}");
                return null;
            }

            var parsed = ParseResponse(json);
            if (parsed is null)
                LastError = $"Could not parse response from {_config.Provider}: {(json.Length > 200 ? json.Substring(0, 200) + "…" : json)}";
            return parsed;
        }
        catch (Exception ex)
        {
            LastError = $"{ex.GetType().Name}: {ex.Message}";
            Console.WriteLine($"[AI] Error: {LastError}");
            return null;
        }
    }

    private (string url, string body) BuildRequest(string systemPrompt, string userMessage)
    {
        var messages = new[]
        {
            new { role = "system", content = systemPrompt },
            new { role = "user", content = userMessage }
        };

        switch (_config.Provider)
        {
            case Provider.Ollama:
            {
                var url = $"{_config.Endpoint.TrimEnd('/')}/api/chat";
                var payload = new { model = _config.Model, messages, stream = false };
                return (url, JsonSerializer.Serialize(payload));
            }
            case Provider.OpenAI:
            {
                var url = $"{_config.Endpoint.TrimEnd('/')}/v1/chat/completions";
                var payload = new { model = _config.Model, messages, temperature = 0.1 };
                return (url, JsonSerializer.Serialize(payload));
            }
            case Provider.GitHubCopilot:
            {
                var url = $"{_config.Endpoint.TrimEnd('/')}/chat/completions";
                var payload = new { model = _config.Model, messages, temperature = 0.1 };
                return (url, JsonSerializer.Serialize(payload));
            }
            case Provider.AzureOpenAI:
            {
                var url = $"{_config.Endpoint.TrimEnd('/')}/openai/deployments/{_config.Model}/chat/completions?api-version={_config.AzureApiVersion}";
                var payload = new { messages, temperature = 0.1 };
                return (url, JsonSerializer.Serialize(payload));
            }
            default:
                throw new InvalidOperationException("AI provider not configured");
        }
    }

    private string? ParseResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Ollama format: { "message": { "content": "..." } }
        if (root.TryGetProperty("message", out var msg) &&
            msg.TryGetProperty("content", out var ollamaContent))
            return ollamaContent.GetString();

        // OpenAI / Azure format: { "choices": [{ "message": { "content": "..." } }] }
        if (root.TryGetProperty("choices", out var choices) &&
            choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.TryGetProperty("message", out var choiceMsg) &&
                choiceMsg.TryGetProperty("content", out var choiceContent))
                return choiceContent.GetString();
        }

        // Bedrock Converse format: { "output": { "message": { "content": [{ "text": "..." }] } } }
        if (root.TryGetProperty("output", out var output) &&
            output.TryGetProperty("message", out var brMsg) &&
            brMsg.TryGetProperty("content", out var brContent) &&
            brContent.GetArrayLength() > 0)
        {
            var firstBlock = brContent[0];
            if (firstBlock.TryGetProperty("text", out var brText))
                return brText.GetString();
        }

        return null;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Agent 1: Script Parsing
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Asks the LLM to extract the push folder path and service names from a
    /// shell script. Returns (pushFolder, services) or null on failure.
    /// Caller should fall back to regex-based parsing if this returns null.
    /// </summary>
    public async Task<ScriptParseResult?> ParseScriptAsync(string scriptContent)
    {
        const string system = """
            You are a shell script analyzer. Given a bash/shell script, extract:
            1. PUSH_FOLDER: The directory where build artifacts are copied/pushed to.
               Look for variables like PUSHFOLDER, DEST, PUSH_DIR, INSTALL_DIR, TARGET_DIR, OUTPUT_DIR.
               Resolve variable expansions where possible (e.g. $HOME → /root).
            2. SERVICES: List of service/component names being built or deployed.
               Look for arrays, loops over service names, or directory listings.

            Respond ONLY in this exact JSON format, no extra text:
            {"push_folder": "/path/to/folder", "services": ["svc1", "svc2"]}

            If you cannot determine a value, use null for push_folder or empty array for services.
            Do NOT invent paths or service names — only extract what is explicitly in the script.
            """;

        var response = await ChatAsync(system, scriptContent);
        if (response is null) return null;

        try
        {
            // Extract JSON from response (LLM might wrap it in markdown code block)
            var jsonStr = ExtractJson(response);
            using var doc = JsonDocument.Parse(jsonStr);
            var root = doc.RootElement;

            string? pushFolder = root.TryGetProperty("push_folder", out var pf) && pf.ValueKind == JsonValueKind.String
                ? pf.GetString() : null;

            var services = new List<string>();
            if (root.TryGetProperty("services", out var svcArr) && svcArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var svc in svcArr.EnumerateArray())
                {
                    var name = svc.GetString();
                    if (!string.IsNullOrWhiteSpace(name))
                        services.Add(name);
                }
            }

            return new ScriptParseResult { PushFolder = pushFolder, Services = services };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[AI] Failed to parse script analysis response: {ex.Message}");
            return null;
        }
    }

    public sealed class ScriptParseResult
    {
        public string? PushFolder { get; init; }
        public List<string> Services { get; init; } = [];
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Agent 2: Build Failure Diagnosis
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Analyzes a Jenkins build log and returns a human-readable diagnosis:
    /// root cause, error classification, and suggested fix.
    /// </summary>
    public async Task<string?> DiagnoseBuildFailureAsync(string consoleLog)
    {
        const string system = """
            You are a Jenkins build failure analyst. Given a Jenkins console log from a FAILED build:

            1. Identify the ROOT CAUSE — the first real error (not downstream effects).
            2. Classify the error type (compilation, test failure, dependency, timeout, infra, permission, etc.).
            3. Suggest a concise fix (1-3 actionable steps).

            Format your response as:
            **Root Cause:** <one-line summary>
            **Error Type:** <classification>
            **Details:** <key error lines from the log>
            **Suggested Fix:**
            - <step 1>
            - <step 2>

            Be concise. Do not repeat the entire log. Focus on actionable information.
            If the log is truncated and you cannot determine the cause, say so.
            """;

        // Truncate log to last 4000 chars to stay within token limits
        var truncated = consoleLog.Length > 4000
            ? "...[truncated]...\n" + consoleLog[^4000..]
            : consoleLog;

        return await ChatAsync(system, truncated);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Agent 3: Evidence Summarization
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Generates an auditor-friendly summary of the evidence bundle.
    /// Takes the manifest content and build metadata.
    /// </summary>
    public async Task<string?> SummarizeEvidenceAsync(
        string manifestContent, int buildNumber, string buildResult, string jobPath, TimeSpan duration)
    {
        const string system = """
            You are a compliance auditor's assistant. Given a witness build evidence manifest,
            generate a professional summary report suitable for audit documentation.

            Include:
            1. Build identification (job, build number, result, duration)
            2. Evidence inventory (number of files, types of evidence collected)
            3. Integrity verification (SHA-256 hashes present/verified)
            4. Recording status (video evidence captured)
            5. Overall assessment (evidence package completeness)

            Format as a clean, professional report with headers.
            Use factual, objective language appropriate for audit records.
            Do NOT add information that is not in the manifest.
            Label this report as "AI-Generated Summary" at the top.
            """;

        var userMsg = $"""
            Job: {jobPath}
            Build: #{buildNumber}
            Result: {buildResult}
            Duration: {duration}

            === Evidence Manifest ===
            {manifestContent}
            """;

        return await ChatAsync(system, userMsg);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Agent 4: Error Recovery Suggestions
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// When the WitnessBuild pipeline itself fails (not Jenkins), provides
    /// recovery suggestions based on the exception and context.
    /// </summary>
    public async Task<string?> SuggestRecoveryAsync(string errorMessage, string context)
    {
        const string system = """
            You are a WitnessBuild pipeline troubleshooting assistant. The tool automates:
            - Jenkins build triggering via REST API
            - PowerPoint presentation recording via COM Interop
            - SSH script execution on Linux servers
            - Evidence collection (video, hashes, manifests)

            Given an error from the pipeline, suggest recovery steps.
            Consider common causes:
            - SSH: key permissions, host unreachable, timeout, auth failure
            - Jenkins: auth token expired, job path wrong, build queue blocked
            - PowerPoint: COM not registered, PPT already open, recording failed
            - FFmpeg: not in PATH, codec issues
            - File system: permissions, disk full, path too long

            Respond concisely with:
            **Likely Cause:** <one line>
            **Recovery Steps:**
            1. <step>
            2. <step>
            3. <step>

            Only suggest steps that are actionable and safe.
            """;

        var userMsg = $"Error: {errorMessage}\n\nContext: {context}";
        return await ChatAsync(system, userMsg);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Agent 5: Witness Script Generation
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// When service discovery fails (regex + SSH + find all returned empty),
    /// asks the AI to analyze the papush script + remote directory listing
    /// and generate a witness bash script with sha1sum commands.
    /// </summary>
    public async Task<string?> GenerateWitnessScriptAsync(
        string papushScriptContent, string remoteDirListing, string pushFolder,
        int buildNumber, string? consoleUrl, string? artifactFileName)
    {
        const string system = """
            You are an expert at creating witness build bash scripts for regulatory compliance.
            Given a papush (make-push) shell script and a remote directory listing,
            generate a witness script that:

            1. Navigates to the push folder
            2. For each service folder that contains Image/ or Src/ subdirectories:
               - cd into the service folder
               - ls
               - mkdir -p WitnessBuild
               - cd into Image/ (or *_Image/ or Iso Image/), ls, sha1sum each .tar.gz/.tgz/.iso file writing to ../WitnessBuild/<file>.sha1
               - cd into Src/ if it exists, ls, sha1sum each .tgz/.tar.gz file writing to ../WitnessBuild/<file>.sha1
            3. If a Jenkins console URL is provided, download it as build.log into the BOM folder's WitnessBuild/ (or, when there is no BOM folder, the first service's WitnessBuild/) and sha1sum it
            4. At the end, cd into each WitnessBuild/ folder and cat every .sha1 file to display checksums

            Rules:
            - Output ONLY the bash script, no explanation, no markdown code blocks
            - Start with #!/usr/bin/env bash
            - Use flat commands (no loops) — each file must be explicitly named for screen recording
            - Use single quotes around paths with special characters
            - Do NOT invent file names — only use names from the directory listing
            - If you cannot determine service structure, create a minimal script that does: find <pushFolder> -type f \( -name "*.tar.gz" -o -name "*.tgz" -o -name "*.iso" \) -exec sha1sum {} \;
            """;

        var userMsg = $"""
            Push Folder: {pushFolder}
            Build Number: {buildNumber}
            Jenkins Console URL: {consoleUrl ?? "(not available)"}
            Artifact: {artifactFileName ?? "(not available)"}

            === PaPush Script Content ===
            {papushScriptContent}

            === Remote Directory Listing (find output) ===
            {remoteDirListing}
            """;

        return await ChatAsync(system, userMsg);
    }

    /// <summary>
    /// When the push folder cannot be determined at all (regex + SSH + AI parsing all failed),
    /// asks the AI to find the likely push folder from a remote directory listing.
    /// Returns the most likely folder path or null.
    /// </summary>
    public async Task<string?> FindPushFolderAsync(string remoteDirListing, string? scriptContent)
    {
        const string system = """
            You are a Linux build system expert. Given a directory listing from a build server,
            identify the push folder — the directory where a build script places compiled service artifacts.

            The push folder typically:
            - Contains subdirectories for each service (e.g., ServiceName/Image/*.tar.gz, ServiceName/Src/*.tgz)
            - Has names containing "make", "installer", "push", "papush", "ACEREST", or similar
            - Was recently modified
            - Is under /root/ or $HOME

            Respond with ONLY the absolute path, nothing else. No explanation.
            If you cannot determine the folder, respond with just: null
            """;

        var userMsg = scriptContent is not null
            ? $"=== Script Content ===\n{scriptContent}\n\n=== Directory Listing ===\n{remoteDirListing}"
            : $"=== Directory Listing ===\n{remoteDirListing}";

        var response = await ChatAsync(system, userMsg);
        if (response is null) return null;

        var path = response.Trim().Trim('"', '\'');
        // Validate it looks like a real path
        return path.StartsWith('/') && !path.Contains('\n') && path != "null" ? path : null;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  AWS Bedrock — Converse API with SigV4
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Calls AWS Bedrock Converse API with AWS Signature V4 authentication.
    /// Supports Claude, Titan, Mistral, and other Bedrock models.
    /// </summary>
    private async Task<string?> ChatBedrockAsync(string systemPrompt, string userMessage)
    {
        var region = _config.AwsRegion;
        var modelId = _config.Model;
        var host = $"bedrock-runtime.{region}.amazonaws.com";
        var path = $"/model/{Uri.EscapeDataString(modelId)}/converse";
        var url = $"https://{host}{path}";

        // Bedrock Converse API payload
        var payload = JsonSerializer.Serialize(new
        {
            system = new[] { new { text = systemPrompt } },
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new[] { new { text = userMessage } }
                }
            },
            inferenceConfig = new { temperature = 0.1, maxTokens = 2048 }
        });

        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var now = DateTime.UtcNow;
        var dateStamp = now.ToString("yyyyMMdd");
        var amzDate = now.ToString("yyyyMMddTHHmmssZ");

        // AWS SigV4 signing
        var payloadHash = HexHash(payloadBytes);
        var canonicalHeaders = $"content-type:application/json\nhost:{host}\nx-amz-date:{amzDate}\n";
        var signedHeaders = "content-type;host;x-amz-date";
        var canonicalRequest = $"POST\n{path}\n\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";

        var credentialScope = $"{dateStamp}/{region}/bedrock/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{HexHash(Encoding.UTF8.GetBytes(canonicalRequest))}";

        var signingKey = GetSignatureKey(_config.AwsSecretKey, dateStamp, region, "bedrock");
        var signature = ToHex(HmacSha256(signingKey, stringToSign));

        var authHeader = $"AWS4-HMAC-SHA256 Credential={_config.AwsAccessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        request.Headers.Add("x-amz-date", amzDate);
        request.Headers.Add("Authorization", authHeader);

        var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            var errBody = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"[AI] Bedrock HTTP {(int)response.StatusCode}: {errBody[..Math.Min(errBody.Length, 200)]}");
            return null;
        }

        var json = await response.Content.ReadAsStringAsync();
        return ParseResponse(json);
    }

    // ── AWS SigV4 helpers ──────────────────────────────────────────────────

    private static string HexHash(byte[] data)
        => ToHex(SHA256.HashData(data));

    private static string ToHex(byte[] data)
        => Convert.ToHexString(data).ToLowerInvariant();

    private static byte[] HmacSha256(byte[] key, string data)
        => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));

    private static byte[] GetSignatureKey(string secret, string dateStamp, string region, string service)
    {
        var kDate = HmacSha256(Encoding.UTF8.GetBytes($"AWS4{secret}"), dateStamp);
        var kRegion = HmacSha256(kDate, region);
        var kService = HmacSha256(kRegion, service);
        return HmacSha256(kService, "aws4_request");
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Helpers
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Extracts JSON from a response that may be wrapped in ```json ... ``` markdown.
    /// </summary>
    private static string ExtractJson(string text)
    {
        text = text.Trim();

        // Remove markdown code fence
        if (text.StartsWith("```"))
        {
            var firstNewline = text.IndexOf('\n');
            if (firstNewline > 0) text = text[(firstNewline + 1)..];
            if (text.EndsWith("```")) text = text[..^3];
            text = text.Trim();
        }

        // Find first { and last }
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start >= 0 && end > start)
            return text[start..(end + 1)];

        return text;
    }

    // ── IDisposable ────────────────────────────────────────────────────────

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _http.Dispose();
    }
}
