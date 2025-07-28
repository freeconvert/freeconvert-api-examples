package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"os"
	"time"

	"github.com/joho/godotenv"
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

// creates a import/url task by sending a request to the FreeConvert API
func createImportUrlTask(reqBody map[string]interface{}) (Task, error) {
	resp, err := freeconvertRequest("POST", "/process/import/url", reqBody)
	if err != nil {
		return Task{}, err
	}
	defer resp.Body.Close()

	var task Task
	if err := json.NewDecoder(resp.Body).Decode(&task); err != nil {
		return Task{}, err
	}

	return task, nil
}

// createJob creates a job with multiple tasks
func createJob(tasks map[string]interface{}) (Job, error) {
	reqBody := map[string]interface{}{
		"tasks": tasks,
	}

	resp, err := freeconvertRequest("POST", "/process/jobs", reqBody)
	if err != nil {
		return Job{}, err
	}
	defer resp.Body.Close()

	var job Job
	if err := json.NewDecoder(resp.Body).Decode(&job); err != nil {
		return Job{}, err
	}

	return job, nil
}

func pollingExample1() error {
	fmt.Println("polling example 1")

	// Create a single task and check for its status until completion
	reqBody := map[string]interface{}{
		"url":      "https://cdn.freeconvert.com/logo_theme.svg",
		"filename": "logo.svg",
	}
	createdTask, err := createImportUrlTask(reqBody)
	if err != nil {
		fmt.Println("Error creating task:", err)
		return err
	}

	taskId := createdTask.ID
	fmt.Println("Task created", taskId)

	for i := 0; i < 10; i++ {
		time.Sleep(2 * time.Second)
		resp, err := freeconvertRequest("GET", "/process/tasks/"+taskId, nil)
		if err != nil {
			return err
		}
		var task Task
		if err := json.NewDecoder(resp.Body).Decode(&task); err != nil {
			resp.Body.Close()
			return err
		}
		resp.Body.Close()
		fmt.Println("Task status:", task.Status)
		if task.Status == "completed" || task.Status == "failed" {
			fmt.Println("Polling ended. status:", task.Status)
			return nil
		}
	}
	fmt.Println("Polling timed out.")
	return nil
}

func pollingExample2() error {
	fmt.Println("polling example 2")

	// Create a job and check for its status until completion.
	tasks := map[string]interface{}{
		"myImport1": map[string]interface{}{
			"operation": "import/url",
			"url":       "https://cdn.freeconvert.com/logo_theme.svg",
			"filename":  "logo.svg",
		},
		"myConvert1": map[string]interface{}{
			"operation":     "convert",
			"input":         "myImport1",
			"output_format": "jpg",
			"options": map[string]interface{}{
				"background": "#FFFFFF",
			},
		},
		"myExport1": map[string]interface{}{
			"operation": "export/url",
			"input":     "myConvert1",
			"filename":  "my-converted-file.jpg",
		},
	}
	createdJob, err := createJob(tasks)
	if err != nil {
		fmt.Println("Error creating job:", err)
		return err
	}
	jobId := createdJob.ID
	fmt.Println("Job created", jobId)

	for i := 0; i < 10; i++ {
		time.Sleep(2 * time.Second)
		resp, err := freeconvertRequest("GET", "/process/jobs/"+jobId, nil)
		if err != nil {
			return err
		}
		var job Job
		if err := json.NewDecoder(resp.Body).Decode(&job); err != nil {
			resp.Body.Close()
			return err
		}
		resp.Body.Close()
		fmt.Println("Job status:", job.Status)
		if job.Status == "completed" || job.Status == "failed" {
			fmt.Println("Polling ended. status:", job.Status)
			if job.Status == "completed" {
				// After ensuring job is complete, we can download the desired result.
				for _, t := range job.Tasks {
					if t.Name == "myExport1" && t.Result != nil {
						fmt.Println("Downloadable converted file url:", t.Result.URL)
					}
				}
			}
			return nil
		}
	}
	fmt.Println("Polling timed out.")
	return nil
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

	if err := pollingExample1(); err != nil {
		fmt.Fprintln(os.Stderr, err)
	}
	if err := pollingExample2(); err != nil {
		fmt.Fprintln(os.Stderr, err)
	}
}
