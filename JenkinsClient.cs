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

    public async Task<bool> DeleteBuildAsync(int buildNumber) =>
        (await DeleteBuildAndResetAsync(buildNumber)).deleted;

    public async Task<(bool deleted, bool buildNumberSet)> DeleteBuildAndResetAsync(int buildNumber)
    {
        try
        {
            if (!_cfg.DeleteFailedBuilds)
            {
                return (false, false);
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

            if (!deleted)
                return (false, false);

            // Reset next build number to the deleted build number
            var numberSet = false;

            // Approach 1: Next Build Number plugin — POST with nextBuildNumber in URL query
            try
            {
                var nextBuildUrl = $"{JobBaseUrl}/nextbuildnumber/submit?nextBuildNumber={buildNumber}";
                var crumb1 = await GetCrumbAsync();
                var nbu1 = new Uri(nextBuildUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
                var req1 = new HttpRequestMessage(HttpMethod.Post, nbu1);
                if (crumb1 is not null)
                    req1.Headers.Add(crumb1.Value.field, crumb1.Value.value);
                var resp1 = await _http.SendAsync(req1);
                if (resp1.IsSuccessStatusCode || resp1.StatusCode == HttpStatusCode.Found)
                {
                    Console.WriteLine($"   ✔ Next build number set to #{buildNumber}");
                    numberSet = true;
                }
            }
            catch { }

            // Approach 2: Next Build Number plugin — POST with form data
            if (!numberSet)
            {
                try
                {
                    var nextBuildUrl = $"{JobBaseUrl}/nextbuildnumber/submit";
                    var crumb2 = await GetCrumbAsync();
                    var nbu2 = new Uri(nextBuildUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
                    var req2 = new HttpRequestMessage(HttpMethod.Post, nbu2)
                    {
                        Content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("nextBuildNumber", buildNumber.ToString())
                        })
                    };
                    if (crumb2 is not null)
                        req2.Headers.Add(crumb2.Value.field, crumb2.Value.value);
                    var resp2 = await _http.SendAsync(req2);
                    if (resp2.IsSuccessStatusCode || resp2.StatusCode == HttpStatusCode.Found)
                    {
                        Console.WriteLine($"   ✔ Next build number set to #{buildNumber} (form)");
                        numberSet = true;
                    }
                }
                catch { }
            }

            // Approach 3: Groovy script console
            if (!numberSet)
            {
                try
                {
                    var jobSegments = _cfg.JobPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    var fullName = string.Join("/", jobSegments);

                    var scriptUrl = $"{_cfg.JenkinsUrl}/scriptText";
                    var groovy = $"def job = Jenkins.instance.getItemByFullName('{fullName}')\n" +
                                 $"if (job == null) {{ job = Jenkins.instance.getItemByFullName('{fullName.Replace("%2F", "/")}') }}\n" +
                                 $"if (job != null) {{ job.updateNextBuildNumber({buildNumber}); println('OK') }} else {{ println('NOT_FOUND') }}";
                    var crumb3 = await GetCrumbAsync();
                    var req3 = new HttpRequestMessage(HttpMethod.Post, scriptUrl)
                    {
                        Content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("script", groovy)
                        })
                    };
                    if (crumb3 is not null)
                        req3.Headers.Add(crumb3.Value.field, crumb3.Value.value);
                    var resp3 = await _http.SendAsync(req3);
                    var body = await resp3.Content.ReadAsStringAsync();
                    if (resp3.IsSuccessStatusCode && body.Contains("OK"))
                    {
                        Console.WriteLine($"   ✔ Next build number set to #{buildNumber} (script)");
                        numberSet = true;
                    }
                    else
                        Console.WriteLine($"   ⚠ Script response: {body.Trim()}");
                }
                catch (Exception ex3)
                {
                    Console.WriteLine($"   [warn] Could not reset build number: {ex3.Message}");
                }
            }

            if (!numberSet)
                Console.WriteLine($"   ⚠ Could not set next build number to #{buildNumber}. Set it manually in Jenkins.");

            return (true, numberSet);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Failed to delete build #{buildNumber}: {ex.Message}");
            return (false, false);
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
            CollectParameters(doc.RootElement, "property", defaults);
            CollectParameters(doc.RootElement, "actions", defaults);
            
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

    private static void CollectParameters(JsonElement root, string arrayName, Dictionary<string, string> sink)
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
                if (string.IsNullOrEmpty(name) || sink.ContainsKey(name)) continue;

                if (IsServiceVersionParameter(name))
                    sink[name] = "";
            }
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

        var serviceBranch = DetermineServiceBranch(jobBranch);
        var requiredPrefix = serviceBranch == "main"
            ? "1.0.0+"
            : "1.0.0-dev+";
        var invalidParameters = parameters
            .Where(parameter => IsServiceVersionParameter(parameter.Key))
            .Select(parameter => (name: parameter.Key, value: parameter.Value,
                valid: parameter.Value.StartsWith(requiredPrefix, StringComparison.OrdinalIgnoreCase)))
            .Where(parameter => !parameter.valid)
            .Select(parameter => $"{parameter.name}={parameter.value}");

        if (invalidParameters.Any())
        {
            throw new InvalidOperationException(
                $"Build was not submitted. Service versions must be latest successful '{serviceBranch}' builds " +
                $"with prefix '{requiredPrefix}'. Invalid values: {string.Join(", ", invalidParameters)}.");
        }
    }

    /// <summary>
    /// Resolves requested service build parameters based on Umbrella Chart branch selection.
    /// - main → use main service builds
    /// - develop → use develop service builds
    /// - feature/proto → use develop service builds (stable baseline)
    /// </summary>
    private async Task ResolveServiceBuildParametersAsync(Dictionary<string, string> parameters)
    {
        // Determine which branch to use for service builds
        var jobBranch = EffectiveJobBranch;
        var branchDisplay = Uri.UnescapeDataString(jobBranch);
        var serviceBranch = DetermineServiceBranch(jobBranch);
        var serviceBranchDisplay = Uri.UnescapeDataString(serviceBranch);
        var unresolvedServices = new List<string>();
        var serviceParameters = parameters.Keys
            .Where(IsServiceVersionParameter)
            .ToArray();
        var serviceJobs = await GetServiceJobsAsync();

        if (serviceBranch != jobBranch)
        {
            Console.WriteLine($"[info] Umbrella Chart branch: {branchDisplay}");
            Console.WriteLine($"[info] Service builds from: {serviceBranchDisplay} (stable baseline for feature branches)");
        }
        else
        {
            Console.WriteLine($"[info] Resolving service builds from branch: {serviceBranchDisplay}");
        }

        // Debug: Show all parameter keys
        Console.WriteLine($"[debug] Available parameters: {string.Join(", ", parameters.Keys)}");

        foreach (var parameterName in serviceParameters)
        {
            var serviceKey = parameterName[..^"_version".Length];
            if (!serviceJobs.TryGetValue(NormalizeServiceName(serviceKey), out var svcName))
            {
                unresolvedServices.Add($"{parameterName} (no matching job under ACERESTCore)");
                continue;
            }

            Console.WriteLine($"[debug]   {svcName}: Resolving parameter '{parameterName}'.");

            try
            {
                var resolved = await ResolveLatestBuildForServiceAsync(svcName, serviceBranch);

                if (resolved is not null)
                {
                    var (buildNum, resolvedBranch) = resolved.Value;
                    // Format semantic version based on branch:
                    // - main: 1.0.0+<buildNumber>
                    // - develop: 1.0.0-dev+<buildNumber>
                    var version = resolvedBranch == "main" 
                        ? $"1.0.0+{buildNum}" 
                        : $"1.0.0-dev+{buildNum}";
                    parameters[parameterName] = version;
                    Console.WriteLine($"[info]   {svcName}: {version} from '{resolvedBranch}'.");
                }
                else
                {
                    unresolvedServices.Add($"{svcName} (no successful {serviceBranch} build)");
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
                $"Build was not submitted. The following service versions could not be resolved from '{serviceBranch}': " +
                string.Join(", ", unresolvedServices) + ". Jenkins default values were not used.");
        }
    }

    private async Task<Dictionary<string, string>> GetServiceJobsAsync()
    {
        var url = BuildJobBaseUrl(_cfg.JenkinsUrl, "ACERESTCore") + "/api/json?tree=jobs[name]";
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

    private async Task<(int buildNumber, string branch)?> ResolveLatestBuildForServiceAsync(string svcName, string branch)
    {
        try
        {
            // Service jobs are directly under ACERESTCore (e.g., "ACERESTCore/PlayerOpsSvc/develop").
            var serviceJobPath = $"ACERESTCore/{svcName}/{branch}";
            var serviceJobUrl = BuildJobBaseUrl(_cfg.JenkinsUrl, serviceJobPath);
            var apiUrl = $"{serviceJobUrl}/lastSuccessfulBuild/api/json?tree=number,url";

            Console.WriteLine($"[debug]   {svcName}: Querying {apiUrl}");
            var json = await GetStringRawAsync(apiUrl);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("number", out var numEl))
            {
                return (numEl.GetInt32(), branch);
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            Console.WriteLine($"[debug]   {svcName}: Branch '{branch}' not found or no successful build yet.");
        }

        return null;
    }

    /// <summary>
    /// Determines which service branch to use for build resolution.
    /// - main → main
    /// - develop/dev → develop
    /// - feature/proto/anything else → develop (stable baseline)
    /// </summary>
    private static string DetermineServiceBranch(string umbrellaChartBranch)
    {
        var normalized = umbrellaChartBranch.ToLowerInvariant();
        
        Console.WriteLine($"[debug] DetermineServiceBranch: input='{umbrellaChartBranch}', normalized='{normalized}'");
        
        // Exact match for main
        if (normalized == "main")
        {
            Console.WriteLine("[debug] DetermineServiceBranch: matched 'main'");
            return "main";
        }
        
        // Exact match for develop or dev
        if (normalized == "develop" || normalized == "dev")
        {
            Console.WriteLine("[debug] DetermineServiceBranch: matched 'develop'");
            return "develop";
        }
        
        // Everything else (feature, proto, hotfix, etc.) → use develop
        Console.WriteLine("[debug] DetermineServiceBranch: defaulting to 'develop' (feature/proto branch)");
        return "develop";
    }

    /// <summary>
    /// Sets the next build number for the job. This is useful after deleting a failed build
    /// to reuse the same build number on retry, avoiding gaps in build history.
    /// </summary>
    public async Task<bool> SetNextBuildNumberAsync(int nextBuildNumber)
    {
        if (nextBuildNumber <= 0)
            return false;

        var setNumberUrl = $"{JobBaseUrl}/nextbuildnumber/submit";
        try
        {
            var crumb = await GetCrumbAsync();
            var snUri = new Uri(setNumberUrl, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
            var request = new HttpRequestMessage(HttpMethod.Post, snUri)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "nextBuildNumber", nextBuildNumber.ToString() }
                })
            };
            
            if (crumb is not null)
                request.Headers.Add(crumb.Value.field, crumb.Value.value);

            var response = await _http.SendAsync(request);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Found)
            {
                Console.WriteLine($"   ✔ Next build number set to #{nextBuildNumber}");
                return true;
            }
            return false;
        }
        catch
        {
            return false;
        }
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