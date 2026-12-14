using Amazon;
using Amazon.SQS;
using Amazon.SQS.Model;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var regionName = builder.Configuration["AWS:Region"] ?? "us-east-1";
builder.Services.AddSingleton<IAmazonSQS>(_ => new AmazonSQSClient(RegionEndpoint.GetBySystemName(regionName)));

var app = builder.Build();

app.MapGet("/health", (IConfiguration config) => Results.Ok(new
{
    status = "ok",
    queueConfigured = !string.IsNullOrWhiteSpace(config["AWS:SQSQueueUrl"])
}));

app.MapPost("/api/messages", async (EnqueueMessage request, IAmazonSQS sqs, IConfiguration config, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Body))
        return Results.BadRequest(new { error = "Message body is required." });
    if (Encoding.UTF8.GetByteCount(request.Body) > 1024 * 1024)
        return Results.BadRequest(new { error = "Message body must be 1 MiB or smaller when encoded as UTF-8." });

    var queueUrl = config["AWS:SQSQueueUrl"];
    if (string.IsNullOrWhiteSpace(queueUrl))
        return Results.Problem("Set AWS__SQSQueueUrl to your SQS queue URL.", statusCode: (int)HttpStatusCode.ServiceUnavailable);

    var response = await sqs.SendMessageAsync(new SendMessageRequest { QueueUrl = queueUrl, MessageBody = request.Body }, ct);
    return Results.Accepted($"/api/messages/{response.MessageId}", new { messageId = response.MessageId });
});

app.MapPost("/api/messages/receive", async (IAmazonSQS sqs, IConfiguration config, CancellationToken ct, int? waitSeconds) =>
{
    var queueUrl = config["AWS:SQSQueueUrl"];
    if (string.IsNullOrWhiteSpace(queueUrl))
        return Results.Problem("Set AWS__SQSQueueUrl to your SQS queue URL.", statusCode: (int)HttpStatusCode.ServiceUnavailable);

    var wait = Math.Clamp(waitSeconds ?? 10, 0, 20);
    var response = await sqs.ReceiveMessageAsync(new ReceiveMessageRequest
    {
        QueueUrl = queueUrl,
        MaxNumberOfMessages = 10,
        WaitTimeSeconds = wait,
        VisibilityTimeout = 30
    }, ct);
    return Results.Ok(response.Messages.Select(message => new
    {
        messageId = message.MessageId,
        body = message.Body,
        receiptHandle = message.ReceiptHandle
    }));
});

app.MapDelete("/api/messages", async ([FromBody] DeleteMessageRequestDto request, IAmazonSQS sqs, IConfiguration config, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.ReceiptHandle))
        return Results.BadRequest(new { error = "Receipt handle is required." });
    var queueUrl = config["AWS:SQSQueueUrl"];
    if (string.IsNullOrWhiteSpace(queueUrl))
        return Results.Problem("Set AWS__SQSQueueUrl to your SQS queue URL.", statusCode: (int)HttpStatusCode.ServiceUnavailable);

    await sqs.DeleteMessageAsync(new Amazon.SQS.Model.DeleteMessageRequest
    {
        QueueUrl = queueUrl,
        ReceiptHandle = request.ReceiptHandle
    }, ct);
    return Results.NoContent();
});

app.MapGet("/", () => Results.Content("""
<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>SQS Queue Starter</title><style>
body{font:16px system-ui,sans-serif;max-width:48rem;margin:3rem auto;padding:0 1rem;color:#182230}main{border:1px solid #d0d5dd;border-radius:12px;padding:2rem}textarea{width:100%;min-height:6rem;box-sizing:border-box;padding:.7rem}button{background:#175cd3;color:white;border:0;border-radius:6px;padding:.65rem 1rem;cursor:pointer;margin:.3rem 0}pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#f2f4f7;padding:1rem;border-radius:6px}.message{border:1px solid #d0d5dd;border-radius:8px;padding:1rem;margin:.8rem 0}
</style></head><body><main><h1>Amazon SQS Queue Starter</h1><p>Send messages to your queue, poll for work, and delete messages after processing.</p>
<form id="send"><label for="body">Message</label><p><textarea id="body" required maxlength="1048576" placeholder="Message body (up to 1 MiB UTF-8)"></textarea></p><button>Send message</button></form>
<button id="receive">Receive messages</button><div id="messages"></div><pre id="status" aria-live="polite">Ready.</pre></main>
<script>
const status=document.querySelector('#status'), messages=document.querySelector('#messages');
document.querySelector('#send').addEventListener('submit',async e=>{e.preventDefault();status.textContent='Sending…';try{const r=await fetch('/api/messages',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({body:document.querySelector('#body').value})});const x=await r.json();status.textContent=r.ok?'Queued message '+x.messageId:(x.detail||x.error||'Send failed.');if(r.ok)e.target.reset()}catch(e){status.textContent='Request failed: '+e.message}});
document.querySelector('#receive').addEventListener('click',async()=>{status.textContent='Polling queue…';messages.replaceChildren();try{const r=await fetch('/api/messages/receive?waitSeconds=10',{method:'POST'});const data=await r.json();if(!r.ok){status.textContent=data.detail||data.error||'Receive failed.';return}status.textContent=data.length?`Received ${data.length} message(s). Delete each only after processing.`:'No messages available.';for(const m of data){const card=document.createElement('section');card.className='message';const body=document.createElement('pre');body.textContent=m.body;const id=document.createElement('small');id.textContent='Message ID: '+m.messageId;const del=document.createElement('button');del.textContent='Delete after processing';del.onclick=async()=>{const d=await fetch('/api/messages',{method:'DELETE',headers:{'Content-Type':'application/json'},body:JSON.stringify({receiptHandle:m.receiptHandle})});if(d.ok){card.remove();status.textContent='Message deleted.'}else status.textContent='Delete failed.'};card.append(id,body,del);messages.append(card)}}catch(e){status.textContent='Request failed: '+e.message}});
</script></body></html>
""", "text/html"));

app.Run();

record EnqueueMessage(string Body);
record DeleteMessageRequestDto(string ReceiptHandle);
