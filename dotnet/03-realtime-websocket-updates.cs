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

await RealtimeWebsocketUpdates.Run();

class RealtimeWebsocketUpdates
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
        Console.WriteLine("=== Realtime Websocket Updates Example ===");
        await WebsocketExample1();
        await WebsocketExample2();
    }

    private static global::SocketIOClient.SocketIO CreateSocket()
    {
        return new global::SocketIOClient.SocketIO("https://notification.freeconvert.com", new SocketIOOptions
        {
            Transport = TransportProtocol.WebSocket,
            Path = "/socket.io",
            Auth = new { token = $"Bearer {apiKey}" }
        });
    }

    private static async Task WebsocketExample1()
    {
        Console.WriteLine("Websocket example 1 - Single task completion");
        using var socket = CreateSocket();

        try
        {
            // Set up event handlers before connecting
            var completionSource = new TaskCompletionSource<bool>();
            string? taskId = null;

            socket.On("task_completed", async response =>
            {
                var data = response.GetValue<JsonElement>();
                var completedTaskId = GetString(data, "id");

                Console.WriteLine($"Task completed event received: {completedTaskId}");

                if (completedTaskId == taskId)
                {
                    Console.WriteLine($"Task completed: {completedTaskId}");
                    await socket.EmitAsync("unsubscribe", $"task.{completedTaskId}");
                    await socket.DisconnectAsync();
                    completionSource.TrySetResult(true);
                }
            });

            socket.OnConnected += (sender, e) =>
            {
                Console.WriteLine("WebSocket connected successfully");
            };

            socket.OnDisconnected += (sender, e) =>
            {
                Console.WriteLine("WebSocket disconnected");
            };

            socket.OnError += (sender, e) =>
            {
                Console.WriteLine($"WebSocket error: {e}");
            };

            // Connect and wait for connection
            await socket.ConnectAsync();

            // Give a moment for connection to stabilize
            await Task.Delay(1000);

            // Create the task
            var taskResponse = await PostAsync($"{baseUrl}/process/import/url", new
            {
                url = "https://cdn.freeconvert.com/logo_theme.svg",
                filename = "logo.svg"
            });

            taskId = taskResponse?.GetValue("id")?.ToString();
            if (string.IsNullOrEmpty(taskId))
            {
                Console.WriteLine("Failed to create task");
                return;
            }

            Console.WriteLine($"Created task: {taskId}");

            // Subscribe to the task
            Console.WriteLine($"Subscribing to task {taskId}...");
            await socket.EmitAsync("subscribe", $"task.{taskId}");

            Console.WriteLine($"Waiting for task {taskId} to complete...");

            // wait for completion or timeout after 60 seconds
            var timeoutTask = Task.Delay(TimeSpan.FromSeconds(60));
            var completedTask = await Task.WhenAny(completionSource.Task, timeoutTask);

            if (completedTask == timeoutTask)
            {
                Console.WriteLine("Websocket example 1 timed out");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in WebsocketExample1: {ex.Message}");
        }
    }

    private static async Task WebsocketExample2()
    {
        Console.WriteLine("Websocket example 2 - Job with multiple tasks");
        using var socket = CreateSocket();

        try
        {
            // Set up event handlers before connecting
            var completionSource = new TaskCompletionSource<bool>();
            var completedTasks = 0;
            var totalTasks = 0;
            string? jobId = null;

            socket.On("task_completed", response =>
            {
                var data = response.GetValue<JsonElement>();
                var taskName = GetString(data, "name");
                var taskId = GetString(data, "id");

                if (!string.IsNullOrEmpty(taskName) && !string.IsNullOrEmpty(taskId))
                {
                    completedTasks++;
                    Console.WriteLine($"Task completed: {taskName} ({completedTasks}/{totalTasks})");
                    _ = socket.EmitAsync("unsubscribe", $"task.{taskId}"); // Fire and forget
                }
            });

            socket.On("job_completed", async response =>
            {
                var data = response.GetValue<JsonElement>();
                var completedJobId = GetString(data, "id");

                Console.WriteLine($"Job completed event received: {completedJobId}");

                if (completedJobId == jobId)
                {
                    Console.WriteLine($"Job completed: {completedJobId}");
                    await socket.EmitAsync("unsubscribe", $"job.{completedJobId}");
                    await socket.DisconnectAsync();
                    completionSource.TrySetResult(true);
                }
            });

            socket.OnConnected += (sender, e) =>
            {
                Console.WriteLine("WebSocket connected successfully");
            };

            socket.OnDisconnected += (sender, e) =>
            {
                Console.WriteLine("WebSocket disconnected");
            };

            socket.OnError += (sender, e) =>
            {
                Console.WriteLine($"WebSocket error: {e}");
            };

            // Connect and wait for connection
            await socket.ConnectAsync();

            // Give a moment for connection to stabilize
            await Task.Delay(1000);

            var jobResponse = await PostAsync($"{baseUrl}/process/jobs", new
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
                        output_format = "jpg"
                    },
                    myExport1 = new
                    {
                        operation = "export/url",
                        input = "myConvert1",
                        filename = "my-converted-file.jpg"
                    }
                }
            });

            jobId = jobResponse?["id"]?.ToString();

            // Handle tasks as either an array or object
            List<JObject> tasksList = new List<JObject>();
            var tasksToken = jobResponse?["tasks"];

            if (tasksToken != null)
            {
                if (tasksToken.Type == JTokenType.Array)
                {
                    // Tasks is an array
                    tasksList = tasksToken.ToObject<List<JObject>>() ?? new List<JObject>();
                    Console.WriteLine($"Tasks received as array with {tasksList.Count} items");
                }
                else if (tasksToken.Type == JTokenType.Object)
                {
                    // Tasks is an object/dictionary
                    var tasksDict = tasksToken.ToObject<Dictionary<string, JObject>>();
                    if (tasksDict != null)
                    {
                        tasksList = tasksDict.Values.ToList();
                        Console.WriteLine($"Tasks received as object with {tasksList.Count} items");
                    }
                }
            }

            if (string.IsNullOrEmpty(jobId) || !tasksList.Any())
            {
                Console.WriteLine("Failed to create job or get job tasks");
                Console.WriteLine($"Job response: {jobResponse}");
                return;
            }

            Console.WriteLine($"Created job: {jobId}");
            totalTasks = tasksList.Count;

            Console.WriteLine($"Subscribing to job {jobId}...");
            await socket.EmitAsync("subscribe", $"job.{jobId}");

            foreach (var task in tasksList)
            {
                var taskId = task["id"]?.ToString();
                if (!string.IsNullOrEmpty(taskId))
                {
                    await socket.EmitAsync("subscribe", $"task.{taskId}");
                    Console.WriteLine($"Subscribed to task: {taskId}");
                }
            }

            Console.WriteLine($"Waiting for job {jobId} to complete...");

            // wait for completion or timeout after 5 minutes
            var timeoutTask = Task.Delay(TimeSpan.FromMinutes(5));
            var completedTask = await Task.WhenAny(completionSource.Task, timeoutTask);

            if (completedTask == timeoutTask)
            {
                Console.WriteLine("Websocket example 2 timed out");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in WebsocketExample2: {ex.Message}");
        }
    }

    // Safely read a string property from a socket event payload (System.Text.Json).
    private static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out var v)
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString())
            : null;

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
}
