package main

import (
	"bytes"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"log"
	"net/http"
	"os"

	"github.com/joho/godotenv"
	engineio_client "github.com/maldikhan/go.socket.io/engine.io/v4/client"
	engineio_client_transport_ws "github.com/maldikhan/go.socket.io/engine.io/v4/client/transport/websocket"
	socketio "github.com/maldikhan/go.socket.io/socket.io/v5/client"
	socketio_v5_parser_default "github.com/maldikhan/go.socket.io/socket.io/v5/parser/default"
	socketio_v5_parser_default_jsoniter "github.com/maldikhan/go.socket.io/socket.io/v5/parser/default/jsoniter"
	"github.com/maldikhan/go.socket.io/utils"
)

// You can generate FreeConvert API key from your user account dashboard.
// Read more at FreeConvert API reference docs: https://www.freeconvert.com/api/v1/
var apiKey string

// FreeConvert API base URL
var baseURL string

// Job represents a job containing multiple tasks
type Job struct {
	ID     string     `json:"id"`
	Status string     `json:"status"`
	Tasks  []Task     `json:"tasks"`
	Result *JobResult `json:"result,omitempty"`
}

// If a job failed, it contains the error reason, including an error code and message.
type JobResult struct {
	ErrorCode string `json:"errorCode"`
	Msg       string `json:"msg"`
}

// Task represents a single task in the FreeConvert API
type Task struct {
	ID     string      `json:"id"`
	Name   string      `json:"name"`
	Status string      `json:"status"`
	Result *TaskResult `json:"result,omitempty"`
}

type TaskResult struct {
	URL       string          `json:"url"`
	Size      int             `json:"size"`
	Form      *TaskResultForm `json:"form"`
	ErrorCode string          `json:"errorCode"`
	Msg       string          `json:"msg"`
}

// TaskResultForm represents the form data required for uploading a file in the "import/upload" task of the FreeConvert API.
// This struct contains the upload URL and any additional parameters needed for the file upload process.
// For more details, see: https://www.freeconvert.com/api/v1/#upload
type TaskResultForm struct {
	URL        string                 `json:"url"`
	Parameters map[string]interface{} `json:"parameters"`
}

// Helper function to make authorized HTTP requests to FreeConvert API
func freeconvertRequest(method, endpoint string, body interface{}) (*http.Response, error) {
	var buf io.Reader
	if body != nil {
		b, err := json.Marshal(body)
		if err != nil {
			return nil, err
		}
		buf = bytes.NewBuffer(b)
	}
	req, err := http.NewRequest(method, baseURL+endpoint, buf)
	if err != nil {
		return nil, err
	}
	req.Header.Set("Content-Type", "application/json")
	req.Header.Set("Accept", "application/json")
	req.Header.Set("Authorization", "Bearer "+apiKey)
	client := &http.Client{}
	return client.Do(req)
}

// Returns a new Socket.IO client configured with WebSocket transport.
func createSocketClient() (*socketio.Client, error) {
	wsTransport, err := engineio_client_transport_ws.NewTransport(
		// Logger for transport layer
		engineio_client_transport_ws.WithLogger(&utils.DefaultLogger{Level: utils.WARN}),
	)
	if err != nil {
		return nil, err
	}

	eioClient, err := engineio_client.NewClient(
		engineio_client.WithRawURL("https://notification.freeconvert.com/socket.io/"),
		engineio_client.WithTransport(wsTransport),
		// Logger for eio layer
		engineio_client.WithLogger(&utils.DefaultLogger{Level: utils.WARN}),
		engineio_client.WithSupportedTransports([]engineio_client.Transport{wsTransport}),
	)
	if err != nil {
		return nil, err
	}

	client, err := socketio.NewClient(
		socketio.WithDefaultNamespace("/"),
		socketio.WithEngineIOClient(eioClient),
		// Logger for socket io layer
		socketio.WithLogger(&utils.DefaultLogger{Level: utils.WARN}),
		socketio.WithParser(socketio_v5_parser_default.NewParser(
			// Logger for parser layer
			socketio_v5_parser_default.WithLogger(&utils.DefaultLogger{Level: utils.WARN}),
			socketio_v5_parser_default.WithPayloadParser(socketio_v5_parser_default_jsoniter.NewPayloadParser(
				// Logger for custom parser layer
				socketio_v5_parser_default_jsoniter.WithLogger(&utils.DefaultLogger{Level: utils.WARN}),
			)),
		)),
	)
	if err != nil {
		return nil, err
	}

	client.SetHandshakeData(map[string]interface{}{"token": "Bearer " + apiKey})
	return client, nil
}

// Create a single import task via REST API
func createImportTask() (string, error) {
	reqBody := map[string]interface{}{
		"url":      "https://cdn.freeconvert.com/logo_theme.svg",
		"filename": "logo.svg",
	}
	resp, err := freeconvertRequest("POST", "/process/import/url", reqBody)
	if err != nil {
		return "", err
	}
	defer resp.Body.Close()
	var respData Task
	if err := json.NewDecoder(resp.Body).Decode(&respData); err != nil {
		return "", err
	}
	return respData.ID, nil
}

// Create a job with multiple tasks via REST API
func createJobWithTasks() (string, []string, error) {
	reqBody := map[string]interface{}{
		"tasks": map[string]interface{}{
			"myImport1": map[string]interface{}{
				"operation": "import/url",
				"url":       "https://cdn.freeconvert.com/logo_theme.svg",
				"filename":  "logo.svg",
			},
			"myConvert1": map[string]interface{}{
				"operation":     "convert",
				"input":         "myImport1",
				"output_format": "jpg",
			},
			"myExport1": map[string]interface{}{
				"operation": "export/url",
				"input":     "myConvert1",
				"filename":  "my-converted-file.jpg",
			},
		},
	}
	resp, err := freeconvertRequest("POST", "/process/jobs", reqBody)
	if err != nil {
		return "", nil, err
	}
	defer resp.Body.Close()
	var respData Job
	if err := json.NewDecoder(resp.Body).Decode(&respData); err != nil {
		return "", nil, err
	}
	var taskIds []string
	for _, t := range respData.Tasks {
		taskIds = append(taskIds, t.ID)
	}
	return respData.ID, taskIds, nil
}

func websocketExample1() {
	fmt.Println("websocket example 1")
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()

	// Create the websocket client
	client, err := createSocketClient()
	if err != nil {
		log.Fatalf("Error creating client: %v", err)
		return
	}

	// Connect to FreeConvert notification service
	if err := client.Connect(ctx); err != nil {
		log.Fatalf("Error connecting to server: %v", err)
	}

	client.On("connect", func() {
		fmt.Println("Websocket Connected")

		// Example 1: Create a single task and subscribe to its completion event
		taskId, err := createImportTask()
		if err != nil {
			log.Printf("Error creating import task: %v", err)
			return
		}

		// Listeners
		client.On("task_completed", func(data Task) {
			fmt.Println("Task completed", data.ID)
			client.Emit("unsubscribe", "task."+data.ID)
			client.Close()
			cancel()
		})

		client.On("task_failed", func(data Task) {
			fmt.Println("Task failed", data.ID)
			client.Emit("unsubscribe", "task."+data.ID)
			client.Close()
			cancel()
		})

		// Subscribe to the task events
		fmt.Println("Start waiting for task", taskId)
		client.Emit("subscribe", "task."+taskId)
	})

	<-ctx.Done()
}

func websocketExample2() {
	fmt.Println("websocket example 2")
	ctx, cancel := context.WithCancel(context.Background())
	defer cancel()

	// Create the websocket client
	client, err := createSocketClient()
	if err != nil {
		log.Fatalf("Error creating client: %v", err)
		return
	}

	// Connect to FreeConvert notification service
	if err := client.Connect(ctx); err != nil {
		log.Fatalf("Error connecting to server: %v", err)
	}

	client.On("connect", func() {
		fmt.Println("Websocket Connected")

		// Example 2: Create a job and subscribe to job and task completion events
		jobId, taskIds, err := createJobWithTasks()
		if err != nil {
			log.Printf("Error creating job: %v", err)
			return
		}

		client.On("task_completed", func(data Task) {
			fmt.Println("Task completed", data.ID)
			client.Emit("unsubscribe", "task."+data.ID)
		})

		client.On("job_completed", func(data Job) {
			fmt.Println("Job completed", data.ID)
			client.Emit("unsubscribe", "job."+data.ID)
			client.Close()
			cancel()
		})

		client.On("job_failed", func(data Job) {
			fmt.Println("Job failed", data.ID)
			client.Emit("unsubscribe", "job."+data.ID)
			client.Close()
			cancel()
		})

		// Subscribe to job events
		fmt.Println("Start waiting for job", jobId)
		client.Emit("subscribe", "job."+jobId)
		// Subscribe to all tasks in the job
		for _, tid := range taskIds {
			client.Emit("subscribe", "task."+tid)
		}
	})

	<-ctx.Done()
}

func main() {
	// Load environment variables from .env file
	err := godotenv.Load()
	if err != nil {
		fmt.Println("Error loading .env file:", err)
		return
	}

	apiKey = os.Getenv("API_KEY")
	baseURL = os.Getenv("BASE_URL")

	websocketExample1()
	websocketExample2()
}
