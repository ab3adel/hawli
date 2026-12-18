using Hawli.BuildingBlocks.Contracts;
using Xunit;

namespace Hawli.BuildingBlocks.Tests;

public class TopologyAndContractsTests
{
    [Fact]
    public void DeadLetterQueueName_AppendsDlqSuffix()
    {
        Assert.Equal("poster.create-post.q.dlq", HawliTopology.GetDeadLetterQueueName(HawliTopology.Queues.PosterCreatePost));
        Assert.Equal("donator.webhooks.q.dlq", HawliTopology.GetDeadLetterQueueName(HawliTopology.Queues.DonatorWebhooks));
        Assert.Equal("notification.events.q.dlq", HawliTopology.GetDeadLetterQueueName(HawliTopology.Queues.NotificationEvents));
    }

    [Fact]
    public void CoreExchanges_MatchHldNames()
    {
        Assert.Equal("hawli.commands", HawliTopology.Exchanges.Commands);
        Assert.Equal("hawli.events", HawliTopology.Exchanges.Events);
        Assert.Equal("hawli.dlx", HawliTopology.Exchanges.DeadLetter);
    }

    [Fact]
    public void IntegrationContracts_PreserveValues()
    {
        var msgId = Guid.NewGuid();
        var subId = Guid.NewGuid();
        var creatorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var cmd = new CreatePostCommand(
            msgId,
            subId,
            creatorId,
            "Medical Aid",
            "Urgent surgery support",
            5000m,
            "USD",
            now.AddDays(30),
            [new PostMediaItem("posts/img1.jpg", "image/jpeg", 1024, 0)],
            now);

        Assert.Equal(msgId, cmd.MessageId);
        Assert.Equal(5000m, cmd.GoalAmount);
        Assert.Single(cmd.MediaItems);
    }
}
