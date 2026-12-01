// dotnet run examples/upload-video.cs ./demo.mp4 "A 30-second demo"
#:project ../src/SocialMCP/SocialMCP.csproj
using SocialMCP;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: dotnet run examples/upload-video.cs <file> [alt text]");
    return 1;
}

using var social = new SocialMCPClient();
var video = await social.Media.UploadAsync(args[0], new UploadOptions { Alt = args.Length > 1 ? args[1] : null });
var post = await social.Posts.CreateAsync(new PostCreateParams
{
    Parts = [new Part("New feature, quick demo 👇", video.Id)],
    PostingTime = PostingSlot.Next,
});
Console.WriteLine($"Scheduled {post.Id} for {post.ScheduledAt:f}");
return 0;
