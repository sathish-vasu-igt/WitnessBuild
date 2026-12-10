using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace WitnessBuild;

sealed class JenkinsClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Settings _cfg;
    private bool _disposed;

    public string JobBaseUrl { get; }
    private string EffectiveJobBranch => !string.IsNullOrWhiteSpace(_cfg.JobBranch)
        ? _cfg.JobBranch
        : Settings.SplitJobPath(_cfg.JobPath).branch;

    public JenkinsClient(Settings cfg)
    {
        _cfg = cfg;
        JobBaseUrl = BuildJobBaseUrl(cfg.JenkinsUrl, cfg.JobPath);

        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(cfg.JenkinsHttpTimeoutSeconds) };
        var creds = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{cfg.JenkinsUser}:{cfg.JenkinsToken}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", creds);
    }

    public static string BuildJobBaseUrl(string jenkinsUrl, string jobPath)
    {
        var segments = jobPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        // Build Jenkins job URL path. Branch names with slashes come pre-encoded as %2F.
        // Join with /job/ separator and return as plain string - do NOT pass to Uri constructor
        // which would re-encode the %2F to %252F.
        var jobPart = string.Join("/", segments.Select(s => $"job/{s}"));
        return $"{jenkinsUrl.TrimEnd('/')}/{jobPart}";
    }

    /// <summary>
    /// Returns the internal <see cref="HttpClient"/> so callers in the same
    /// pipeline can reuse credentials without creating additional instances.
    /// </summary>
    public HttpClient Http => _http;

    /// <summary>
    /// Sends a GET request without re-encoding %2F in the URL.
    /// Standard HttpClient.GetStringAsync creates a Uri internally, which
    /// re-encodes %2F → %252F and breaks Jenkins branch URLs like proto%2FVerify-Witness.
    /// </summary>
    private async Task<string> GetStringRawAsync(string url)
    {
        var uri = new Uri(url, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// Recursively fetches all job paths from Jenkins starting at <paramref name="parentPath"/>.
    /// For folder-type jobs, recurses into children. Returns leaf job paths
    /// (multibranch pipelines or freestyle jobs) relative to the Jenkins root.
    /// <paramref name="maxDepth"/> limits recursion to prevent infinite loops.
    /// </summary>
    public async Task<List<string>> FetchJobsRecursiveAsync(string parentPath = "", int maxDepth = 2)
    {
        var results = new List<string>();
        await FetchJobsCoreAsync(parentPath, results, 0, maxDepth);
        return results;
    }

    private async Task FetchJobsCoreAsync(string path, List<string> results, int depth, int maxDepth)
    {
        if (depth > maxDepth) return;

        var baseUrl = string.IsNullOrWhiteSpace(path)
            ? _cfg.JenkinsUrl.TrimEnd('/')
            : BuildJobBaseUrl(_cfg.JenkinsUrl, path);

        var apiUrl = $"{baseUrl}/api/json?tree=jobs[name,_class,jobs[name]]";

        try
        {
            var json = await _http.GetStringAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("jobs", out var jobs))
                return;

            foreach (var job in jobs.EnumerateArray())
            {
                var name = job.GetProperty("name").GetString();
                if (string.IsNullOrWhiteSpace(name)) continue;

                var jobClass = job.TryGetProperty("_class", out var cls) ? cls.GetString() ?? "" : "";
                var childPath = string.IsNullOrWhiteSpace(path) ? name : $"{path}/{name}";

                // Folder → recurse deeper
                if (jobClass.Contains("Folder", StringComparison.OrdinalIgnoreCase) ||
                    jobClass.Contains("OrganizationFolder", StringComparison.OrdinalIgnoreCase))
                {
                    await FetchJobsCoreAsync(childPath, results, depth + 1, maxDepth);
                }
                // Multibranch pipeline or leaf job → add as selectable repo
                else if (jobClass.Contains("MultiBranch", StringComparison.OrdinalIgnoreCase) ||
                         jobClass.Contains("WorkflowMultiBranch", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(childPath);
                }
                else
                {
                    // Regular pipeline/freestyle — also a valid selection
                    results.Add(childPath);
                }
            }
        }
        catch (HttpRequestException)
        {
            // Silently skip inaccessible folders
        }
    }

    /// <summary>
    /// Fetches the list of branch job names from a multibranch pipeline.
    /// <paramref name="jobBasePath"/> is the path without the branch segment
    /// (e.g. "ACERESTCore/ACEREST.UmbrellaChart").
    /// Returns a list of branch names as they appear in Jenkins (URL-encoded).
    /// </summary>
    public async Task<List<string>> FetchBranchesAsync(string jobBasePath)
    {
        var baseUrl = BuildJobBaseUrl(_cfg.JenkinsUrl, jobBasePath);
        var apiUrl = $"{baseUrl}/api/json?tree=jobs[name,color]";

        var json = await _http.GetStringAsync(apiUrl);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var branches = new List<string>();
        if (root.TryGetProperty("jobs", out var jobs))
        {
            foreach (var job in jobs.EnumerateArray())
            {
                var name = job.GetProperty("name").GetString();
                if (!string.IsNullOrWhiteSpace(name))
                    branches.Add(name);
            }
        }

        return branches;
    }

    /// <summary>
    /// Triggers a build and returns (httpStatus, queueId).
    /// </summary>
    public async Task<(int status, long queueId)> TriggerBuildAsync()
    {
        // 1. Discover service-version parameter names and resolve their values.
        // A parameterized job MUST be triggered via /buildWithParameters; calling /build
        // returns HTTP 400. A non-parameterized job MUST use /build; /buildWithParameters
        // also 400's. Jenkins supplies defaults for parameters omitted from this request.
        var parameters = await GetParameterDefaultsAsync();
        ApplyUserJobParameters(parameters);

        // 2. If the job has a SCRIPT parameter, try to populate it from the last
        // successful build's artifacts (tools/make-*.sh).
        if (parameters.ContainsKey("SCRIPT"))
        {
            try
            {
                var artifactsUrl = $"{JobBaseUrl}/lastSuccessfulBuild/api/json?tree=artifacts[relativePath]";
                var artifactsJson = await GetStringRawAsync(artifactsUrl);
                using var artifactsDoc = JsonDocument.Parse(artifactsJson);

                if (artifactsDoc.RootElement.TryGetProperty("artifacts", out var artifacts))
                {
                    foreach (var artifact in artifacts.EnumerateArray())
                    {
                        var relativePath = artifact.GetProperty("relativePath").GetString();
                        if (relativePath is not null &&
                            relativePath.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) &&
                            Path.GetFileName(relativePath).StartsWith("make-", StringComparison.OrdinalIgnoreCase) &&
                            relativePath.EndsWith(".sh", StringComparison.OrdinalIgnoreCase))
                        {
                            parameters["SCRIPT"] = relativePath;
                            break;
                        }
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                Console.WriteLine($"[info] No prior successful build found ({ex.Message}). Using default SCRIPT value.");
            }
        }

        var crumb = await GetCrumbAsync();
        HttpRequestMessage request;

        if (parameters.Count > 0)
        {
            EnsureServiceBuildParametersAreResolved(parameters);

            // Build URL as string to avoid Uri class re-encoding %2F
            var buildUrl = $"{JobBaseUrl}/buildWithParameters";
            var buildUri = new Uri(buildUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            request = new HttpRequestMessage(HttpMethod.Post, buildUri);
            request.Content = new FormUrlEncodedContent(parameters);
            Console.WriteLine($"[info] Triggering parameterized build with {parameters.Count} param(s):");
            foreach (var kvp in parameters.OrderBy(k => k.Key))
            {
                var displayValue = kvp.Value.Length > 50 ? kvp.Value.Substring(0, 50) + "..." : kvp.Value;
                Console.WriteLine($"[info]   {kvp.Key} = {displayValue}");
            }
        }
        else
        {
            var buildUrl = $"{JobBaseUrl}/build";
            var buildUri = new Uri(buildUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            request = new HttpRequestMessage(HttpMethod.Post, buildUri);
            // For non-parameterized builds, send empty form body to avoid "Nothing is submitted"
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>());
            Console.WriteLine("[info] Triggering non-parameterized build.");
        }

        Console.WriteLine($"[info] POST {request.RequestUri}");

        if (crumb is not null)
        {
            request.Headers.Add(crumb.Value.field, crumb.Value.value);
            Console.WriteLine($"[info] Added Jenkins crumb: {crumb.Value.field}");
        }
        else
        {
            Console.WriteLine("[warn] No Jenkins crumb found - build may fail if CSRF protection is enabled.");
        }

        var resp = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Console.WriteLine($"[info] Jenkins response: {(int)resp.StatusCode} {resp.StatusCode}");
        
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new HttpRequestException(
                $"Jenkins build trigger failed ({(int)resp.StatusCode} {resp.StatusCode}). " +
                $"URL: {request.RequestUri}. Body: {Truncate(body, 500)}");
        }

        // Jenkins returns Location in response header (201 Created) or as a redirect (302/303)
        var location = resp.Headers.Location?.ToString();
        
        if (string.IsNullOrEmpty(location))
        {
            // Check for redirect responses that might have Location elsewhere
            var body = await resp.Content.ReadAsStringAsync();
            Console.WriteLine($"[debug] Response headers: {string.Join(", ", resp.Headers.Select(h => $"{h.Key}={string.Join(";", h.Value)}"))}");
            Console.WriteLine($"[debug] Response body (first 500 chars): {Truncate(body, 500)}");
            throw new InvalidOperationException(
                $"Jenkins did not return a queue Location header. " +
                $"Status: {resp.StatusCode}. This usually means the job parameters are incorrect or CSRF protection blocked the request. " +
                $"Check Jenkins job configuration and ensure the crumb is valid.");
        }

        var queueId = long.Parse(location.TrimEnd('/').Split('/').Last());
        return ((int)resp.StatusCode, queueId);
    }

    /// <summary>
    /// Polls the queue item until an executor picks it up. Returns (buildNumber, buildUrl).
    /// </summary>
    public async Task<(int buildNumber, string buildUrl)> WaitForExecutableAsync(long queueId, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        var queueUrl = $"{_cfg.JenkinsUrl.TrimEnd('/')}/queue/item/{queueId}/api/json";

        while (DateTimeOffset.UtcNow < deadline)
        {
            var json = await _http.GetStringAsync(queueUrl);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("executable", out var exe) &&
                exe.ValueKind == JsonValueKind.Object)
            {
                var number = exe.GetProperty("number").GetInt32();
                var url = exe.GetProperty("url").GetString()!;
                return (number, url);
            }

            await Task.Delay(_cfg.JenkinsPollIntervalSeconds * 1000);
        }

        throw new TimeoutException($"Build did not start within {timeout.TotalSeconds}s (queue ID {queueId}).");
    }

    /// <summary>
    /// Polls the build until it finishes. Returns (result, fullBuildJson).
    /// </summary>
    public async Task<(string result, JsonElement buildInfo)> WaitForResultAsync(int buildNumber, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        var buildApiUrl = $"{JobBaseUrl}/{buildNumber}/api/json";

        while (DateTimeOffset.UtcNow < deadline)
        {
            var json = await GetStringRawAsync(buildApiUrl);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.GetProperty("building").GetBoolean())
            {
                var result = root.GetProperty("result").GetString() ?? "UNKNOWN";
                return (result, root.Clone());
            }

            await Task.Delay(_cfg.JenkinsPollIntervalSeconds * 1000);
        }

        throw new TimeoutException($"Build #{buildNumber} did not complete within {timeout.TotalSeconds}s.");
    }

    /// <summary>
    /// Streams the progressive console log to a file and a JSONL file.
    /// </summary>
    public async Task StreamConsoleLogAsync(int buildNumber, string logPath, string jsonlPath)
    {
        var logUrl = $"{JobBaseUrl}/{buildNumber}/logText/progressiveText";
        long start = 0;
        bool more = true;

        await using var logWriter = new StreamWriter(logPath, false, new UTF8Encoding(false));
        await using var jsonlWriter = new StreamWriter(jsonlPath, false, new UTF8Encoding(false));

        while (more)
        {
            var reqUri = new Uri($"{logUrl}?start={start}", new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var req = new HttpRequestMessage(HttpMethod.Get, reqUri);
            var resp = await _http.SendAsync(req);

            var text = await resp.Content.ReadAsStringAsync();
            if (!string.IsNullOrEmpty(text))
            {
                await logWriter.WriteAsync(text);
                await logWriter.FlushAsync();

                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var entry = JsonSerializer.Serialize(new
                    {
                        ts = DateTimeOffset.UtcNow,
                        build = buildNumber,
                        line = line.TrimEnd('\r')
                    });
                    await jsonlWriter.WriteLineAsync(entry);
                }
                await jsonlWriter.FlushAsync();
            }

            if (resp.Headers.TryGetValues("X-Text-Size", out var sizes))
                start = long.Parse(sizes.First());

            more = resp.Headers.TryGetValues("X-More-Data", out var moreVals) &&
                   string.Equals(moreVals.FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);

            if (more)
                await Task.Delay(2000);
        }
    }

    /// <summary>
    /// Downloads all artifacts from a given build into the target directory.
    /// </summary>
    public async Task DownloadArtifactsAsync(int buildNumber, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        var apiUrl = $"{JobBaseUrl}/{buildNumber}/api/json?tree=artifacts[relativePath]";
        var json = await GetStringRawAsync(apiUrl);
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("artifacts", out var artifacts))
            return;

        foreach (var artifact in artifacts.EnumerateArray())
        {
            var relativePath = artifact.GetProperty("relativePath").GetString();
            if (string.IsNullOrEmpty(relativePath))
                continue;

            var downloadUrl = $"{JobBaseUrl}/{buildNumber}/artifact/{relativePath}";
            var destPath = Path.Combine(targetDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            var destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);

            var dlUri = new Uri(downloadUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var dlReq = new HttpRequestMessage(HttpMethod.Get, dlUri);
            var dlResp = await _http.SendAsync(dlReq);
            dlResp.EnsureSuccessStatusCode();
            await using var stream = await dlResp.Content.ReadAsStreamAsync();
            await using var fs = File.Create(destPath);
            await stream.CopyToAsync(fs);
        }
    }

    public async Task<(bool ok, HttpStatusCode status)> VerifyAccessAsync()
    {
        try
        {
            var verifyUri = new Uri($"{JobBaseUrl}/api/json", new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var request = new HttpRequestMessage(HttpMethod.Get, verifyUri);
            var response = await _http.SendAsync(request);
            return (response.IsSuccessStatusCode, response.StatusCode);
        }
        catch (HttpRequestException)
        {
            return (false, default);
        }
    }

    public async Task<bool> StopBuildAsync(int buildNumber)
    {
        try
        {
            var stopUrl = $"{JobBaseUrl}/{buildNumber}/stop";
            var crumb = await GetCrumbAsync();

            var stopUri = new Uri(stopUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var request = new HttpRequestMessage(HttpMethod.Post, stopUri);
            if (crumb is not null)
                request.Headers.Add(crumb.Value.field, crumb.Value.value);

            var resp = await _http.SendAsync(request);
            Console.WriteLine($"   Stop build #{buildNumber}: HTTP {(int)resp.StatusCode}");
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Failed to stop build #{buildNumber}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Full plain-text console log of a build.</summary>
    public Task<string> GetConsoleTextAsync(int buildNumber) =>
        GetStringRawAsync($"{JobBaseUrl}/{buildNumber}/consoleText");

    /// <summary>
    /// Deletes a build. The build number is intentionally NOT reset for reuse: pipelines name
    /// GitOps branches, artifacts and installer versions after it (e.g. 3.0.0+N), so reusing a
    /// number collides with what the deleted build already pushed.
    /// </summary>
    public async Task<bool> DeleteBuildAsync(int buildNumber)
    {
        try
        {
            if (!_cfg.DeleteFailedBuilds)
            {
                return false;
            }
            var apiUrl = $"{JobBaseUrl}/{buildNumber}/api/json?tree=building";
            try
            {
                var json = await GetStringRawAsync(apiUrl);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.GetProperty("building").GetBoolean())
                {
                    Console.WriteLine($"   Build #{buildNumber} is still running — stopping first...");
                    await StopBuildAsync(buildNumber);
                    await Task.Delay(5000);
                }
            }
            catch
            {
                // Build may already be gone — continue with delete
            }

            var deleteUrl = $"{JobBaseUrl}/{buildNumber}/doDelete";
            var crumb = await GetCrumbAsync();

            var deleteUri = new Uri(deleteUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var request = new HttpRequestMessage(HttpMethod.Post, deleteUri);
            if (crumb is not null)
                request.Headers.Add(crumb.Value.field, crumb.Value.value);

            var resp = await _http.SendAsync(request);
            Console.WriteLine($"   Delete build #{buildNumber}: HTTP {(int)resp.StatusCode}");
            var deleted = resp.IsSuccessStatusCode || resp.StatusCode == HttpStatusCode.Found;

            return deleted;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Failed to delete build #{buildNumber}: {ex.Message}");
            return false;
        }
    }

    private async Task<(string field, string value)?> GetCrumbAsync()
    {
        try
        {
            var crumbUrl = $"{_cfg.JenkinsUrl.TrimEnd('/')}/crumbIssuer/api/json";
            var crumbJson = await _http.GetStringAsync(crumbUrl);
            using var crumbDoc = JsonDocument.Parse(crumbJson);
            var field = crumbDoc.RootElement.GetProperty("crumbRequestField").GetString()!;
            var value = crumbDoc.RootElement.GetProperty("crumb").GetString()!;
            return (field, value);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Fetches the job's parameter definitions and returns a (name → default value) map.
    /// Returns an empty dictionary for unparameterized jobs.
    /// </summary>
    private async Task<Dictionary<string, string>> GetParameterDefaultsAsync()
    {
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var url = $"{JobBaseUrl}/api/json?tree=property[parameterDefinitions[name]],actions[parameterDefinitions[name]]";
            Console.WriteLine($"[debug] Fetching parameter names from: {url}");
            
            var json = await GetStringRawAsync(url);
            Console.WriteLine($"[debug] Parameter API response length: {json.Length} chars");
            
            using var doc = JsonDocument.Parse(json);
            CollectParameters(doc.RootElement, "property", defaults, _jobParameterNames);
            CollectParameters(doc.RootElement, "actions", defaults, _jobParameterNames);
            
            Console.WriteLine($"[debug] Found {defaults.Count} parameter(s) in job definition");
            if (defaults.Count == 0)
            {
                Console.WriteLine($"[warn] Job appears to have NO parameters. Response JSON: {(json.Length > 1000 ? json.Substring(0, 1000) + "..." : json)}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[error] Could not fetch parameter definitions: {ex.Message}");
            Console.WriteLine($"[error] Stack trace: {ex.StackTrace}");
        }

        var jobBranch = EffectiveJobBranch;
        if (!string.IsNullOrEmpty(jobBranch))
        {
            if (defaults.Count == 0)
            {
                throw new InvalidOperationException(
                    "Build was not submitted because Jenkins returned no parameter definitions. " +
                    "Service version defaults must not be used.");
            }

            Console.WriteLine($"[debug] JobBranch detected: {jobBranch}");
            await ResolveServiceBuildParametersAsync(defaults);
        }
        else
        {
            throw new InvalidOperationException(
                "Build was not submitted because the selected Jenkins branch is not present in JobPath.");
        }

        return defaults;
    }

    private static void CollectParameters(JsonElement root, string arrayName, Dictionary<string, string> sink, HashSet<string> allNames)
    {
        if (!root.TryGetProperty(arrayName, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return;
        foreach (var item in arr.EnumerateArray())
        {
            if (!item.TryGetProperty("parameterDefinitions", out var defs) || defs.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var def in defs.EnumerateArray())
            {
                if (!def.TryGetProperty("name", out var nameEl)) continue;
                var name = nameEl.GetString();
                if (string.IsNullOrEmpty(name)) continue;
                allNames.Add(name);
                if (sink.ContainsKey(name)) continue;

                if (IsServiceVersionParameter(name))
                    sink[name] = "";
            }
        }
    }

    /// <summary>All parameter names defined on the job (filled by <see cref="GetParameterDefaultsAsync"/>).</summary>
    private readonly HashSet<string> _jobParameterNames = new(StringComparer.Ordinal);

    /// <summary>A user-selectable Jenkins job parameter (e.g. a SkipAPITests checkbox).</summary>
    public sealed record JobParameterDefinition(
        string Name, string Type, string DefaultValue, IReadOnlyList<string> Choices, string Description)
    {
        public bool IsBoolean => Type.Contains("Boolean", StringComparison.OrdinalIgnoreCase);
        public bool IsChoice => Choices.Count > 0;
    }

    /// <summary>
    /// Returns the job's parameters that the user may set in the UI. Service version
    /// parameters and SCRIPT are excluded because they are resolved automatically.
    /// </summary>
    public async Task<List<JobParameterDefinition>> FetchJobParametersAsync()
    {
        var url = $"{JobBaseUrl}/api/json?tree=property[parameterDefinitions[name,type,description,choices,defaultParameterValue[value]]]";
        var json = await GetStringRawAsync(url);
        using var doc = JsonDocument.Parse(json);
        var result = new List<JobParameterDefinition>();

        if (!doc.RootElement.TryGetProperty("property", out var props) || props.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var def in props.EnumerateArray()
                     .Where(p => p.TryGetProperty("parameterDefinitions", out var d) && d.ValueKind == JsonValueKind.Array)
                     .SelectMany(p => p.GetProperty("parameterDefinitions").EnumerateArray()))
        {
            var name = def.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrEmpty(name) || !IsUserSelectableParameter(name) || result.Any(r => r.Name == name))
                continue;

            var type = def.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            var description = def.TryGetProperty("description", out var ds) ? ds.GetString() ?? "" : "";
            var defaultValue = def.TryGetProperty("defaultParameterValue", out var dv) &&
                               dv.ValueKind == JsonValueKind.Object &&
                               dv.TryGetProperty("value", out var v)
                ? JsonValueToString(v)
                : "";
            var choices = def.TryGetProperty("choices", out var ch) && ch.ValueKind == JsonValueKind.Array
                ? ch.EnumerateArray().Select(c => c.GetString() ?? "").ToList()
                : [];

            result.Add(new JobParameterDefinition(name, type, defaultValue, choices, description));
        }

        return result;
    }

    private static bool IsUserSelectableParameter(string name) =>
        !IsServiceVersionParameter(name) && !string.Equals(name, "SCRIPT", StringComparison.Ordinal);

    private static string JsonValueToString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => value.GetRawText()
    };

    /// <summary>
    /// Adds the user-chosen values from <see cref="Settings.JobParameters"/> for parameters
    /// that exist on this job. Parameters not chosen keep their Jenkins defaults.
    /// </summary>
    private void ApplyUserJobParameters(Dictionary<string, string> parameters)
    {
        foreach (var (name, value) in _cfg.JobParameters)
        {
            if (!IsUserSelectableParameter(name))
                continue;

            if (!_jobParameterNames.Contains(name))
            {
                Console.WriteLine($"[debug] Skipping parameter '{name}': not defined on this job.");
                continue;
            }

            parameters[name] = value;
            Console.WriteLine($"[info] Build parameter selected in UI: {name} = {value}");
        }
    }

    private void EnsureServiceBuildParametersAreResolved(Dictionary<string, string> parameters)
    {
        var jobBranch = EffectiveJobBranch;
        if (string.IsNullOrWhiteSpace(jobBranch))
        {
            throw new InvalidOperationException(
                "Build was not submitted because no Jenkins branch was selected. " +
                "Service version parameters cannot be resolved safely.");
        }

        var serviceBranch = ResolveServiceBranch(jobBranch, _cfg.ServiceBranch);
        var overrides = ParseServiceOverrides(_cfg.ServiceOverrides);
        var requiredPrefix = serviceBranch == "main"
            ? "1.0.0+"
            : "1.0.0-dev+";

        bool IsValid(string name, string value) =>
            UsesSelectedServiceBranch || overrides.ContainsKey(NormalizeServiceName(name[..^"_version".Length]))
                ? ServiceVersionPattern.IsMatch(value)
                : value.StartsWith(requiredPrefix, StringComparison.OrdinalIgnoreCase);

        var invalidParameters = parameters
            .Where(parameter => IsServiceVersionParameter(parameter.Key))
            .Where(parameter => !IsValid(parameter.Key, parameter.Value))
            .Select(parameter => $"{parameter.Key}={parameter.Value}")
            .ToList();

        if (invalidParameters.Count > 0)
        {
            var expected = UsesSelectedServiceBranch
                ? "a version read from the build artifact (e.g. 1.0.0+48)"
                : $"prefix '{requiredPrefix}'";
            throw new InvalidOperationException(
                $"Build was not submitted. Service versions must be latest successful " +
                $"'{Uri.UnescapeDataString(serviceBranch)}' builds with {expected}. " +
                $"Invalid values: {string.Join(", ", invalidParameters)}.");
        }
    }

    private static readonly System.Text.RegularExpressions.Regex ServiceVersionPattern =
        new(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\+\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>True when the user picked a service branch instead of Auto.</summary>
    private bool UsesSelectedServiceBranch => !string.IsNullOrWhiteSpace(_cfg.ServiceBranch);

    private const string DefaultServiceJobsFolder = "ACERESTCore";

    /// <summary>
    /// Jenkins folder holding the service jobs: the parent folder of the selected job
    /// (e.g. "ACERESTCore" for "ACERESTCore/ACEREST.UmbrellaChart/develop").
    /// </summary>
    private string ServiceJobsFolder
    {
        get
        {
            var basePath = !string.IsNullOrWhiteSpace(_cfg.JobBasePath)
                ? _cfg.JobBasePath
                : Settings.SplitJobPath(_cfg.JobPath).basePath;
            var segments = basePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments.Length >= 2 ? string.Join("/", segments[..^1]) : DefaultServiceJobsFolder;
        }
    }

    /// <summary>
    /// Resolves requested service build parameters.
    /// Auto (no service branch selected): original behaviour — main → main, everything else → develop,
    /// version formatted as 1.0.0+N (main) or 1.0.0-dev+N.
    /// Selected service branch or per-service override: latest successful build of that branch,
    /// version read from its chart artifact (e.g. "svc-1.0.0+48.tgz").
    /// </summary>
    private async Task ResolveServiceBuildParametersAsync(Dictionary<string, string> parameters)
    {
        var jobBranch = EffectiveJobBranch;
        var branchDisplay = Uri.UnescapeDataString(jobBranch);
        var serviceBranch = ResolveServiceBranch(jobBranch, _cfg.ServiceBranch);
        var serviceBranchDisplay = Uri.UnescapeDataString(serviceBranch);
        var serviceFolder = ServiceJobsFolder;
        var unresolvedServices = new List<string>();
        var serviceParameters = parameters.Keys
            .Where(IsServiceVersionParameter)
            .ToArray();
        var serviceJobs = await GetServiceJobsAsync(serviceFolder);

        Console.WriteLine($"[info] Umbrella Chart branch: {branchDisplay}");
        Console.WriteLine(UsesSelectedServiceBranch
            ? $"[info] Service builds from: {serviceBranchDisplay} (selected)"
            : $"[info] Service builds from: {serviceBranchDisplay} (auto)");

        // Debug: Show all parameter keys
        Console.WriteLine($"[debug] Available parameters: {string.Join(", ", parameters.Keys)}");

        var overrides = ParseServiceOverrides(_cfg.ServiceOverrides);

        foreach (var parameterName in serviceParameters)
        {
            var serviceKey = parameterName[..^"_version".Length];
            var normalizedKey = NormalizeServiceName(serviceKey);
            var branchForService = serviceBranch;
            var isOverride = overrides.TryGetValue(normalizedKey, out var ov);
            string svcName;

            if (isOverride)
            {
                svcName = ov.job;
                if (!string.IsNullOrWhiteSpace(ov.branch))
                    branchForService = ov.branch.Replace("/", "%2F");
                Console.WriteLine($"[info]   {serviceKey}: override → job '{svcName}', branch '{Uri.UnescapeDataString(branchForService)}'.");
            }
            else if (!serviceJobs.TryGetValue(normalizedKey, out svcName!))
            {
                unresolvedServices.Add($"{parameterName} (no matching job under {serviceFolder}; add a Service override)");
                continue;
            }

            // Override job names containing '/' are full Jenkins paths; otherwise they live in the service folder.
            var serviceJobBase = svcName.Contains('/') ? svcName : $"{serviceFolder}/{svcName}";
            var artifactName = UsesSelectedServiceBranch || isOverride ? serviceKey : null;
            var branchForServiceDisplay = Uri.UnescapeDataString(branchForService);
            Console.WriteLine($"[debug]   {svcName}: Resolving parameter '{parameterName}'.");

            try
            {
                var resolved = await ResolveLatestBuildForServiceAsync(serviceJobBase, svcName, branchForService, artifactName);

                if (resolved is not null)
                {
                    var (buildNum, version) = resolved.Value;
                    parameters[parameterName] = version;
                    Console.WriteLine($"[info]   {svcName}: {version} (build #{buildNum}) from '{branchForServiceDisplay}'.");
                }
                else
                {
                    unresolvedServices.Add($"{svcName} (no successful {branchForServiceDisplay} build)");
                }
            }
            catch (Exception ex)
            {
                unresolvedServices.Add($"{svcName} ({ex.Message})");
            }
        }

        if (unresolvedServices.Count > 0)
        {
            throw new InvalidOperationException(
                $"Build was not submitted. The following service versions could not be resolved: " +
                string.Join(", ", unresolvedServices) + ". Jenkins default values were not used.");
        }
    }

    private async Task<Dictionary<string, string>> GetServiceJobsAsync(string serviceFolder)
    {
        var url = BuildJobBaseUrl(_cfg.JenkinsUrl, serviceFolder) + "/api/json?tree=jobs[name]";
        var json = await GetStringRawAsync(url);
        using var doc = JsonDocument.Parse(json);
        var jobs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (doc.RootElement.TryGetProperty("jobs", out var jobElements))
        {
            foreach (var job in jobElements.EnumerateArray())
            {
                var name = job.GetProperty("name").GetString();
                if (!string.IsNullOrWhiteSpace(name))
                    jobs[NormalizeServiceName(name)] = name;
            }
        }

        return jobs;
    }

    private static bool IsServiceVersionParameter(string name) =>
        name.EndsWith("_version", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeServiceName(string name) =>
        string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    /// <summary>
    /// Gets the latest successful build of <paramref name="serviceJobBase"/>/<paramref name="branch"/>.
    /// When <paramref name="artifactName"/> is null the original version format is used
    /// (1.0.0+N for main, 1.0.0-dev+N otherwise); otherwise the version is read from the
    /// "&lt;artifactName&gt;-&lt;version&gt;.tgz" chart artifact.
    /// </summary>
    private async Task<(int buildNumber, string version)?> ResolveLatestBuildForServiceAsync(
        string serviceJobBase, string svcName, string branch, string? artifactName)
    {
        try
        {
            var serviceJobUrl = BuildJobBaseUrl(_cfg.JenkinsUrl, $"{serviceJobBase}/{branch}");
            var tree = artifactName is null ? "number,url" : "number,artifacts[fileName]";
            var apiUrl = $"{serviceJobUrl}/lastSuccessfulBuild/api/json?tree={tree}";

            Console.WriteLine($"[debug]   {svcName}: Querying {apiUrl}");
            var json = await GetStringRawAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("number", out var numEl))
                return null;

            var buildNumber = numEl.GetInt32();
            if (artifactName is null)
            {
                var legacyVersion = branch == "main"
                    ? $"1.0.0+{buildNumber}"
                    : $"1.0.0-dev+{buildNumber}";
                return (buildNumber, legacyVersion);
            }

            var artifactNames = doc.RootElement.TryGetProperty("artifacts", out var artifacts)
                ? artifacts.EnumerateArray()
                    .Select(a => a.TryGetProperty("fileName", out var f) ? f.GetString() : null)
                    .OfType<string>()
                : [];

            var version = ExtractChartVersion(artifactName, artifactNames);
            if (version is null)
            {
                Console.WriteLine($"[warn]   {svcName}: Build #{buildNumber} has no '{artifactName}-<version>.tgz' artifact.");
                return null;
            }

            return (buildNumber, version);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            Console.WriteLine($"[debug]   {svcName}: Branch '{Uri.UnescapeDataString(branch)}' not found or no successful build yet.");
        }

        return null;
    }

    /// <summary>
    /// Reads the chart version from artifact names such as "bucketsbalancessvc-1.0.0+48.tgz"
    /// (release/main), "bucketsbalancessvc-1.1.0-dev+63.tgz" (develop) or "acerest-configsvc-1.0.0+38.tgz".
    /// </summary>
    internal static string? ExtractChartVersion(string svcName, IEnumerable<string> artifactFileNames)
    {
        var pattern = new System.Text.RegularExpressions.Regex(
            $@"^(?:[0-9A-Za-z._]+-)*{System.Text.RegularExpressions.Regex.Escape(svcName)}-(?<v>\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\+\d+)\.tgz$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return artifactFileNames
            .Select(name => pattern.Match(name))
            .Where(m => m.Success)
            .Select(m => m.Groups["v"].Value)
            .FirstOrDefault();
    }

    /// <summary>
    /// Parses per-service overrides, one per line or ';'-separated:
    /// "mysvc=OtherJob@release/1.2" or "mysvc=Folder/OtherJob@release/1.2".
    /// Key is the parameter prefix (before "_version"); "@branch" is optional and
    /// defaults to the selected service branch.
    /// </summary>
    internal static Dictionary<string, (string job, string? branch)> ParseServiceOverrides(string? text)
    {
        var result = new Dictionary<string, (string job, string? branch)>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text))
            return result;

        foreach (var line in text.Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = NormalizeServiceName(line[..eq]);
            var target = line[(eq + 1)..].Trim();
            var at = target.IndexOf('@');
            var job = (at >= 0 ? target[..at] : target).Trim();
            var branch = at >= 0 ? target[(at + 1)..].Trim() : null;

            if (key.Length > 0 && job.Length > 0)
                result[key] = (job, string.IsNullOrWhiteSpace(branch) ? null : branch);
        }

        return result;
    }

    /// <summary>
    /// Determines which service branch to use for build resolution (Jenkins-encoded, '/' as %2F).
    /// An explicit <paramref name="selectedServiceBranch"/> always wins. Otherwise (Auto, original behaviour):
    /// - main → main
    /// - develop/dev → develop
    /// - feature/proto/release/anything else → develop (stable baseline)
    /// </summary>
    internal static string ResolveServiceBranch(string umbrellaChartBranch, string? selectedServiceBranch)
    {
        if (!string.IsNullOrWhiteSpace(selectedServiceBranch))
            return selectedServiceBranch.Trim().Replace("/", "%2F");

        var normalized = umbrellaChartBranch.Trim().ToLowerInvariant();

        if (normalized == "main")
            return "main";

        return "develop";
    }

    private static string Truncate(string s, int max) =>
        string.IsNullOrEmpty(s) || s.Length <= max ? s : s[..max] + "…";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _http.Dispose();
    }
}