# SQS Queue Starter

A small ASP.NET Core app that demonstrates an Amazon SQS work queue. It has a browser UI and JSON endpoints to enqueue, long-poll, and delete messages. Messages become visible again after the 30-second visibility timeout if they are not deleted, so delete only after successful processing.

## Requirements

- .NET 10 SDK
- AWS CLI v2
- An AWS account and an SQS standard queue
- An IAM Identity Center profile with access to the queue

## Configure and run

Sign in with a named IAM Identity Center profile:

```powershell
aws configure sso --profile sqs-queue-local
aws sso login --profile sqs-queue-local
$env:AWS_PROFILE = "sqs-queue-local"
```

Create a standard queue (or create one in the SQS console):

```powershell
aws sqs create-queue --queue-name sqs-queue-starter --region us-east-1 --query QueueUrl --output text
```

Copy the returned URL and set it for the app, then run the project:

```powershell
$env:AWS__Region = "us-east-1"
$env:AWS__SQSQueueUrl = "https://sqs.us-east-1.amazonaws.com/123456789012/sqs-queue-starter"
Set-Location SqsQueueStarter
dotnet run
```

Open the URL printed by `dotnet run`. Use the form to send a message and **Receive messages** to poll the queue. Received messages are hidden temporarily; delete each after processing it. If not deleted, SQS makes it visible again when the visibility timeout expires.

## API

- `GET /health` — health check and whether a queue URL is configured
- `POST /api/messages` — JSON body `{"body":"hello"}` sends one message
- `POST /api/messages/receive?waitSeconds=10` — long-polls and returns up to 10 messages
- `DELETE /api/messages` — JSON body `{"receiptHandle":"..."}` deletes a received message

## IAM permissions

The identity used for setup needs `sqs:CreateQueue` to run the CLI command. At runtime, grant only the queue actions the app uses, scoped to the queue ARN:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": ["sqs:SendMessage", "sqs:ReceiveMessage", "sqs:DeleteMessage"],
      "Resource": "arn:aws:sqs:us-east-1:123456789012:my-queue"
    }
  ]
}
```

The app uses the AWS SDK credential chain and does not store AWS credentials in the project. Replace the sample queue ARN with your own. Never commit access keys or secrets.
