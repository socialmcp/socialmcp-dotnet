# Changelog

## Unreleased

- X Articles: `Posts.CreateAsync(new PostCreateParams { Article = new Article(title, cover), Text = … })` publishes the text (Markdown) as a long-form post on X. `Part.Article` does the same on a part, for `Posts.UpdateAsync` and `Overrides`.
- `Post.Kind` can be `article`; `NetworkInfo` has `Articles` and `Documents`; an account's `X` has `AllowsArticles`.

## 0.1.0

First release: posts (create, list with auto-paging, list what changed since a time with `UpdatedSince`, get, update, cancel, retry, delete), media and streaming video uploads, accounts, networks, posting slots, settings, login links. Typed exceptions, safe retries with idempotency keys, `CancellationToken` everywhere, and `services.AddSocialMCP()` in `SocialMCP.Extensions.DependencyInjection`.
