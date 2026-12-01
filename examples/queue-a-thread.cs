// dotnet run examples/queue-a-thread.cs
// Puts a thread in your next open posting slot.
#:project ../src/SocialMCP/SocialMCP.csproj
using SocialMCP;

using var social = new SocialMCPClient();
var post = await social.Posts.CreateAsync(new PostCreateParams
{
    Parts =
    [
        new Part("Three things we learned shipping our first 100 releases 🧵"),
        new Part("1. Small releases are easier to roll back."),
        new Part("2. Changelogs are marketing. Write them for people."),
        new Part("3. Post about every release. Nobody sees the ones you don’t."),
    ],
    PostingTime = PostingSlot.Next,
});
Console.WriteLine($"Queued for {post.ScheduledAt:f}");
