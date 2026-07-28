#:package Newtonsoft.Json@13.0.3
#:package SocketIOClient@3.1.2
#:package DotNetEnv@3.1.1
/** AOT is disabled because SocketIOClient uses reflection-based serialization to
 map Socket.IO event payloads onto CLR types. Native AOT trims that metadata away,
 so the socket connects but event payloads fail to deserialize at runtime. **/
#:property PublishAot=false

using System.Text;
using System.Text.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SocketIOClient;
using SocketIOClient.Transport;
using DotNetEnv;

await ComplexWorkflowExample.Run();

class ComplexWorkflowExample
{
    private static readonly HttpClient client = new HttpClient();
    private static string? apiKey;
    private static string? baseUrl;

    public static async Task Run()
    {
        try
        {
            // Load environment variables from .env file
            Env.Load();

            apiKey = Environment.GetEnvironmentVariable("API_KEY");
            baseUrl = Environment.GetEnvironmentVariable("BASE_URL");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(baseUrl))
            {
                Console.WriteLine("API_KEY or BASE_URL not found in environment variables");
                return;
            }

            // Set up HTTP client headers
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

            await RunComplexWorkflow();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Error: {e.Message}");
            Console.WriteLine($"Stack trace: {e.StackTrace}");
        }
        finally
        {
            client.Dispose();
        }
    }

    static async Task RunComplexWorkflow()
    {
        Console.WriteLine("=== Complex FreeConvert Workflow ===");
        Console.WriteLine("This workflow will:");
        Console.WriteLine("1. Generate a PDF containing 3 images as 3 pages");
        Console.WriteLine("   - Page 1: Screenshot of freeconvert.com website");
        Console.WriteLine("   - Page 2: Transparent PNG image of a dice roll");
        Console.WriteLine("   - Page 3: JPG image of a tree");
        Console.WriteLine("2. Generate a small thumbnail of the dice roll image with orange background");
        Console.WriteLine("3. Archive the PDF and the thumbnail to a zip package");
        Console.WriteLine();

        using var socket = CreateSocket();

        try
        {
            var completionSource = new TaskCompletionSource<bool>();
            string? jobId = null;

            // Set up all event handlers BEFORE connecting
            SetupEventHandlers(socket, completionSource);

            // Connect to WebSocket
            Console.WriteLine("Connecting to WebSocket...");
            await socket.ConnectAsync();

            // Wait for connection to stabilize
            await Task.Delay(2000);

            // Create the complex job
            Console.WriteLine("Creating complex job...");
            var jobResponse = await CreateComplexJob();

            jobId = jobResponse?["id"]?.ToString();

            if (string.IsNullOrEmpty(jobId))
            {
                Console.WriteLine("Failed to create job");
                Console.WriteLine($"Job response: {jobResponse}");
                return;
            }

            Console.WriteLine($"Created job: {jobId}");
            Console.WriteLine("Waiting for job updates....");

            // Subscribe to job events
            await socket.EmitAsync("subscribe", $"job.{jobId}");

            // Subscribe to all task events
            await SubscribeToTasks(socket, jobResponse);

            // Wait for completion or timeout
            var timeoutTask = Task.Delay(TimeSpan.FromMinutes(10)); // Longer timeout for complex job
            var completedTask = await Task.WhenAny(completionSource.Task, timeoutTask);

            if (completedTask == timeoutTask)
            {
                Console.WriteLine("Workflow timed out after 10 minutes");

                // Check job status manually
                var statusResponse = await GetAsync($"{baseUrl}/process/jobs/{jobId}");
                Console.WriteLine($"Final job status: {statusResponse}");
            }
            else
            {
                Console.WriteLine("Workflow completed successfully!");
                await DisplaySuccessResults(jobId);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in RunComplexWorkflow: {ex.Message}");
            Console.WriteLine($"Stack trace: {ex.StackTrace}");
        }
    }

    // Safely read a string property from a socket event payload (System.Text.Json).
    private static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out var v)
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString())
            : null;

    private static void SetupEventHandlers(global::SocketIOClient.SocketIO socket, TaskCompletionSource<bool> completionSource)
    {
        socket.OnConnected += (sender, e) =>
        {
            Console.WriteLine("WebSocket connected successfully");
        };

        socket.OnDisconnected += (sender, e) =>
        {
            Console.WriteLine($"WebSocket disconnected: {e}");
        };

        socket.OnError += (sender, e) =>
        {
            Console.WriteLine($"WebSocket error: {e}");
        };

        socket.On("task_started", response =>
        {
            try
            {
                var data = response.GetValue<JsonElement>();
                var taskName = GetString(data, "name") ?? "Unknown Task";
                var taskId = GetString(data, "id") ?? "Unknown ID";
                Console.WriteLine($"Task started: {taskName} (ID: {taskId})");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in task_started handler: {ex.Message}");
                try
                {
                    Console.WriteLine($"Raw response: {response.GetValue<JToken>()}");
                }
                catch (Exception innerEx)
                {
                    Console.WriteLine($"Failed to get raw response: {innerEx.Message}");
                }
            }
        });

        socket.On("task_completed", response =>
        {
            try
            {
                var data = response.GetValue<JsonElement>();
                var taskName = GetString(data, "name") ?? "Unknown Task";
                var taskId = GetString(data, "id") ?? string.Empty;

                Console.WriteLine($"Task completed: {taskName}");

                if (!string.IsNullOrEmpty(taskId))
                {
                    _ = socket.EmitAsync("unsubscribe", $"task.{taskId}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in task_completed handler: {ex.Message}");
                try
                {
                    Console.WriteLine($"Raw response: {response.GetValue<JToken>()}");
                }
                catch (Exception innerEx)
                {
                    Console.WriteLine($"Failed to get raw response: {innerEx.Message}");
                }
            }
        });

        socket.On("task_failed", response =>
        {
            try
            {
                var data = response.GetValue<JsonElement>();
                var taskName = GetString(data, "name") ?? "Unknown Task";
                var taskId = GetString(data, "id") ?? string.Empty;
                var error = GetString(data, "error") ?? "No error details";

                Console.WriteLine($"Task failed: {taskName}");
                Console.WriteLine($"Error details: {error}");

                if (!string.IsNullOrEmpty(taskId))
                {
                    _ = socket.EmitAsync("unsubscribe", $"task.{taskId}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in task_failed handler: {ex.Message}");
                try
                {
                    Console.WriteLine($"Raw response: {response.GetValue<JToken>()}");
                }
                catch (Exception innerEx)
                {
                    Console.WriteLine($"Failed to get raw response: {innerEx.Message}");
                }
            }
        });

        socket.On("job_completed", async response =>
        {
            try
            {
                var data = response.GetValue<JsonElement>();
                var jobId = GetString(data, "id");

                Console.WriteLine($"Job completed: {jobId}");

                if (!string.IsNullOrEmpty(jobId))
                {
                    await socket.EmitAsync("unsubscribe", $"job.{jobId}");
                    await socket.DisconnectAsync();
                    completionSource.TrySetResult(true);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in job_completed handler: {ex.Message}");
            }
        });

        socket.On("job_failed", async response =>
        {
            try
            {
                var data = response.GetValue<JsonElement>();
                var jobId = GetString(data, "id");

                Console.WriteLine($"Job failed: {jobId}");

                if (!string.IsNullOrEmpty(jobId))
                {
                    await socket.EmitAsync("unsubscribe", $"job.{jobId}");
                    await socket.DisconnectAsync();
                    completionSource.TrySetResult(false);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in job_failed handler: {ex.Message}");
            }
        });
    }

    private static async Task<JObject?> CreateComplexJob()
    {
        var jobDefinition = new
        {
            tasks = new
            {
                // Import FreeConvert webpage
                fcWebpage = new
                {
                    operation = "import/webpage",
                    url = "https://www.freeconvert.com"
                },

                // Convert the webpage to a png
                webpageScreenshot = new
                {
                    operation = "convert",
                    input = "fcWebpage",
                    output_format = "png",
                    options = new
                    {
                        viewport_width = 300,
                        png_compression_level = "lossy",
                        png_convert_quality = 80
                    }
                },

                // Import an image of dice roll
                diceImage = new
                {
                    operation = "import/url",
                    url = "https://upload.wikimedia.org/wikipedia/commons/thumb/4/47/PNG_transparency_demonstration_1.png/280px-PNG_transparency_demonstration_1.png"
                },

                // Import an image of a tree
                treeImage = new
                {
                    operation = "import/url",
                    url = "https://upload.wikimedia.org/wikipedia/commons/thumb/c/ca/Larix_decidua_Aletschwald.jpg/800px-Larix_decidua_Aletschwald.jpg"
                },

                // Merge the 3 images to a PDF
                mergedPdf = new
                {
                    operation = "merge",
                    input = new[] { "webpageScreenshot", "diceImage", "treeImage" },
                    output_format = "pdf",
                    options = new
                    {
                        pdf_page_size = "1240.2x1753.95",
                        pdf_orientation = "portrait",
                        pdf_image_alignment = "Center",
                        enlarge_images_to_fit = true
                    }
                },

                // Convert dice image to a small jpg to be used as a thumbnail with orange background
                thumbnail = new
                {
                    operation = "convert",
                    input = "diceImage",
                    output_format = "jpg",
                    options = new
                    {
                        image_resize_percentage = 60,
                        background = "#FF9900",
                        jpg_convert_compression_level = 80
                    }
                },

                // Export the thumbnail to get the desired filename (instead of auto-generated GUID filename)
                thumbnailExport = new
                {
                    operation = "export/url",
                    input = "thumbnail",
                    filename = "Thumbnail.jpg"
                },

                // Final export of the thumbnail and the PDF as a Zip archive
                finalExport = new
                {
                    operation = "export/url",
                    input = new[] { "thumbnailExport", "mergedPdf" },
                    archive_multiple_files = true,
                    filename = "FinalPackage.zip"
                }
            }
        };

        return await PostAsync($"{baseUrl}/process/jobs", jobDefinition);
    }

    private static async Task SubscribeToTasks(global::SocketIOClient.SocketIO socket, JObject? jobResponse)
    {
        var tasksToken = jobResponse?["tasks"];

        if (tasksToken != null)
        {
            List<JObject> tasksList = new List<JObject>();

            if (tasksToken.Type == JTokenType.Array)
            {
                tasksList = tasksToken.ToObject<List<JObject>>() ?? new List<JObject>();
            }
            else if (tasksToken.Type == JTokenType.Object)
            {
                var tasksDict = tasksToken.ToObject<Dictionary<string, JObject>>();
                if (tasksDict != null)
                {
                    tasksList = tasksDict.Values.ToList();
                }
            }

            Console.WriteLine($"Subscribing to {tasksList.Count} tasks...");

            foreach (var task in tasksList)
            {
                var taskId = task["id"]?.ToString();
                if (!string.IsNullOrEmpty(taskId))
                {
                    await socket.EmitAsync("subscribe", $"task.{taskId}");
                    Console.WriteLine($"Subscribed to task: {taskId}");
                }
            }
        }
    }

    private static async Task DisplaySuccessResults(string jobId)
    {
        try
        {
            Console.WriteLine("Fetching final result...");
            var jobResponse = await GetAsync($"{baseUrl}/process/jobs/{jobId}");

            if (jobResponse != null)
            {
                var tasksToken = jobResponse["tasks"];

                if (tasksToken != null)
                {
                    List<JObject> tasksList = new List<JObject>();

                    if (tasksToken.Type == JTokenType.Array)
                    {
                        tasksList = tasksToken.ToObject<List<JObject>>() ?? new List<JObject>();
                    }
                    else if (tasksToken.Type == JTokenType.Object)
                    {
                        var tasksDict = tasksToken.ToObject<Dictionary<string, JObject>>();
                        if (tasksDict != null)
                        {
                            tasksList = tasksDict.Values.ToList();
                        }
                    }

                    var finalExportTask = tasksList.FirstOrDefault(t => t["name"]?.ToString() == "finalExport");

                    if (finalExportTask != null)
                    {
                        var downloadUrl = finalExportTask["result"]?["url"]?.ToString();
                        if (!string.IsNullOrEmpty(downloadUrl))
                        {
                            Console.WriteLine();
                            Console.WriteLine("=== SUCCESS! ===");
                            Console.WriteLine($"Download URL: {downloadUrl}");
                            Console.WriteLine();
                            Console.WriteLine("Your final package contains:");
                            Console.WriteLine("- PDF with 3 pages (FreeConvert website, dice image, tree image)");
                            Console.WriteLine("- Thumbnail.jpg (60% size dice image with orange background)");
                        }
                        else
                        {
                            Console.WriteLine("Final export task completed but no download URL found");
                            Console.WriteLine($"Task result: {finalExportTask["result"]}");
                        }
                    }
                    else
                    {
                        Console.WriteLine("Final export task not found in completed job");
                        Console.WriteLine("Available tasks:");
                        foreach (var task in tasksList)
                        {
                            Console.WriteLine($"- {task["name"]} (Status: {task["status"]})");
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error displaying results: {ex.Message}");
        }
    }

    private static global::SocketIOClient.SocketIO CreateSocket()
    {
        return new global::SocketIOClient.SocketIO("https://notification.freeconvert.com/", new SocketIOOptions
        {
            Transport = TransportProtocol.WebSocket,
            Path = "/socket.io",
            Auth = new { token = $"Bearer {apiKey}" }
        });
    }

    private static async Task<JObject?> PostAsync(string url, object data)
    {
        try
        {
            var json = JsonConvert.SerializeObject(data, Formatting.Indented);
            Console.WriteLine($"POST {url}");
            Console.WriteLine($"Request body: {json}");

            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await client.PostAsync(url, content);

            var responseContent = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"Response status: {response.StatusCode}");

            response.EnsureSuccessStatusCode();
            return JsonConvert.DeserializeObject<JObject>(responseContent);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in PostAsync: {ex.Message}");
            throw;
        }
    }

    private static async Task<JObject?> GetAsync(string url)
    {
        try
        {
            Console.WriteLine($"GET {url}");
            var response = await client.GetAsync(url);
            var responseContent = await response.Content.ReadAsStringAsync();
            Console.WriteLine($"Response status: {response.StatusCode}");

            response.EnsureSuccessStatusCode();
            return JsonConvert.DeserializeObject<JObject>(responseContent);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in GetAsync: {ex.Message}");
            throw;
        }
    }
}
