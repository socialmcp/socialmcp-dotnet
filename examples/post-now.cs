// dotnet run examples/post-now.cs "Shipped dark mode today"
// Outside this repo, swap the line below for: #:package SocialMCP@0.1.*
#:project ../src/SocialMCP/SocialMCP.csproj
using SocialMCP;

using var social = new SocialMCPClient(); // reads SOCIALMCP_API_KEY
var post = await social.Posts.CreateAsync(new PostCreateParams
{
    Text = args.Length > 0 ? args[0] : "Hello from the SocialMCP .NET SDK 👋",
});
foreach (var target in post.Targets)
    Console.WriteLine($"{target.Network} ({target.Account}): {target.Status}");
