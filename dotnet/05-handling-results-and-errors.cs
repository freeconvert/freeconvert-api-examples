#:package Newtonsoft.Json@13.0.3
#:package DotNetEnv@3.1.1

using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DotNetEnv;

await HandlingResultsAndErrors.Run();

class HandlingResultsAndErrors
{
    private static readonly HttpClient client = new HttpClient();
    private static string? apiKey;
    private static string? baseUrl;

    public static async Task Run()
    {
        try
        {
            // load environment variables from .env file
            Env.Load();

            apiKey = Environment.GetEnvironmentVariable("API_KEY");
            baseUrl = Environment.GetEnvironmentVariable("BASE_URL");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(baseUrl))
            {
                Console.WriteLine("API_KEY or BASE_URL not found in environment variables");
                return;
            }

            // set up HTTP client headers
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

            await RunApp();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Error: {e.Message}");
        }
        finally
        {
            client.Dispose();
        }
    }

    static async Task RunApp()
    {
        Console.WriteLine("=== Handling Results and Errors Example ===");
        await DemonstrateErrorHandling();
    }

    private static async Task DemonstrateErrorHandling()
    {
        try
        {
            Console.WriteLine("Creating a job with a deliberate error...");

            // Create a job with a deliberate error (input_format = mp4 for a non-video file)
            var jobPayload = new
            {
                tasks = new
                {
                    myImport1 = new
                    {
                        operation = "import/url",
                        url = "https://cdn.freeconvert.com/logo_theme.svg",
                        filename = "logo.svg"
                    },
                    myConvert1 = new
                    {
                        operation = "convert",
                        input = "myImport1",
                        input_format = "mp4", // deliberate error
                        output_format = "mp3"
                    },
                    myExport1 = new
                    {
                        operation = "export/url",
                        input = "myConvert1"
                    }
                }
            };

            var jobResponse = await PostAsync($"{baseUrl}/process/jobs", jobPayload);
            var jobId = jobResponse?["id"]?.ToString();

            if (string.IsNullOrEmpty(jobId))
            {
                Console.WriteLine("Failed to create job");
                return;
            }

            Console.WriteLine($"Created job: {jobId}");
            await ProcessJobResults(jobId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in DemonstrateErrorHandling: {ex.Message}");
        }
    }

    private static async Task ProcessJobResults(string jobId)
    {
        try
        {
            Console.WriteLine("Waiting for job to complete...");
            var jobStatus = await WaitForJobByPolling(jobId);

            // Check overall job status
            var status = jobStatus?["status"]?.ToString();
            if (status == "completed")
            {
                Console.WriteLine("Job completed successfully");
            }
            else if (status == "failed")
            {
                var result = jobStatus?["result"];
                if (result != null)
                {
                    Console.WriteLine($"Job failed. [{result["errorCode"]}] - {result["msg"]}");
                }
                else
                {
                    Console.WriteLine("Job failed with no error details");
                }
            }

            // Process individual task results
            var tasks = jobStatus?["tasks"] as JArray;
            if (tasks != null)
            {
                Console.WriteLine("\nTask Results:");
                Console.WriteLine(new string('=', 50));

                foreach (var task in tasks)
                {
                    var taskName = task?["name"]?.ToString() ?? "unknown";
                    var taskStatus = task?["status"]?.ToString() ?? "unknown";
                    var result = task?["result"];

                    Console.WriteLine($"\nTask: {taskName}");
                    Console.WriteLine($"Status: {taskStatus}");

                    if (taskStatus == "completed" && result != null)
                    {
                        var url = result["url"]?.ToString();
                        if (!string.IsNullOrEmpty(url))
                        {
                            Console.WriteLine($"Result URL: {url}");
                        }
                        else
                        {
                            Console.WriteLine("Completed with no URL");
                        }
                    }
                    else if (taskStatus == "failed" && result != null)
                    {
                        Console.WriteLine($"Error: [{result["errorCode"]}] {result["msg"]}");
                    }

                    Console.WriteLine(new string('-', 50));
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error processing job results: {ex.Message}");
        }
    }

    private static async Task<JObject> WaitForJobByPolling(string jobId)
    {
        const int maxAttempts = 10;
        const int delayMs = 2000;

        for (int i = 0; i < maxAttempts; i++)
        {
            try
            {
                await Task.Delay(delayMs);
                Console.WriteLine($"Checking job status (attempt {i + 1}/{maxAttempts})...");

                var response = await GetAsync($"{baseUrl}/process/jobs/{jobId}");
                if (response == null)
                {
                    Console.WriteLine("Failed to get job status");
                    continue;
                }

                var status = response["status"]?.ToString();
                if (status == "completed" || status == "failed")
                {
                    return response;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error while polling job status: {ex.Message}");
            }
        }

        throw new Exception("Polling timeout - job did not complete in the expected time");
    }

    private static async Task<JObject?> PostAsync(string url, object data)
    {
        var content = new StringContent(
            JsonConvert.SerializeObject(data),
            Encoding.UTF8,
            "application/json"
        );

        var response = await client.PostAsync(url, content);
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<JObject>(responseContent);
    }

    private static async Task<JObject?> GetAsync(string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<JObject>(responseContent);
    }
}
