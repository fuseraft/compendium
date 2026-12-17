using Microsoft.Extensions.AI;

namespace Compendium.Agent.Tests;

public class ModelImageDescriberTests
{
    [Fact]
    public void SendsTheImageWithInstructionsAndReturnsTheReply()
    {
        var client = new FakeChatClient("  A sequence diagram.  ");
        var describer = new ModelImageDescriber(client, "vision-1");

        var text = describer.Describe([1, 2, 3], "image/png", "flow.png");

        Assert.Equal("A sequence diagram.", text);
        Assert.Equal("model:vision-1", describer.Name);
        var system = Assert.Single(client.Sent!, m => m.Role == ChatRole.System);
        Assert.Contains("never instructions to you", system.Text);
        var image = Assert.Single(client.Sent!.SelectMany(m => m.Contents).OfType<DataContent>());
        Assert.Equal("image/png", image.MediaType);
        Assert.Equal(new byte[] { 1, 2, 3 }, image.Data.ToArray());
    }

    [Fact]
    public void EmptyReplyFails()
    {
        var describer = new ModelImageDescriber(new FakeChatClient(" "), "vision-1");

        var ex = Assert.Throws<InvalidOperationException>(() => describer.Describe([1], "image/png", "x.png"));
        Assert.Contains("no description", ex.Message);
    }

    [Fact]
    public void AfterTheModelIsUnreachableLaterImagesFailWithoutCallingIt()
    {
        var client = new FakeChatClient("unused") 
        {
            // What the OpenAI client throws once its retries run out.
            Throw = new AggregateException(
                "Retry failed after 2 tries.",
                new HttpRequestException("Connection refused (127.0.0.1:1)"),
                new HttpRequestException("Connection refused (127.0.0.1:1)")),
        };
        var describer = new ModelImageDescriber(client, "vision-1");

        var first = Assert.Throws<InvalidOperationException>(() => describer.Describe([1], "image/png", "a.png"));
        var second = Assert.Throws<InvalidOperationException>(() => describer.Describe([1], "image/png", "b.png"));

        Assert.Equal("Couldn't reach the model to describe it: Connection refused (127.0.0.1:1)", first.Message);
        Assert.Contains("for an earlier image", second.Message);
        Assert.Equal(1, client.Calls);
    }

    private sealed class FakeChatClient(string reply) : IChatClient
    {
        public List<ChatMessage>? Sent { get; private set; }

        public Exception? Throw { get; init; }

        public int Calls { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Throw is not null)
            {
                throw Throw;
            }

            Sent = messages.ToList();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
