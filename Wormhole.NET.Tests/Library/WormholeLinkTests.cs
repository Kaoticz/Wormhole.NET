namespace Wormhole.Tests.Library;

/// <summary>
/// Tests share links.
/// </summary>
public sealed class WormholeLinkTests
{
    private const string _secretKey = "AAECAwQFBgcICQoLDA0ODw";

    /// <summary>
    /// Reads a link and writes it back.
    /// </summary>
    /// <param name="text">The text of the link.</param>
    [Test]
    [Arguments("https://wormhole.app/Ab3-_x#" + _secretKey)]
    [Arguments("  https://WORMHOLE.app/Ab3-_x/#" + _secretKey + "\n")]
    public async Task ReadsLinkAsync(string text)
    {
        var link = WormholeLink.Parse(text);

        await Assert.That(link.RoomId).IsEqualTo("Ab3-_x");
        await Assert.That(link.SecretKey).IsEqualTo(_secretKey);
        await Assert.That(link.ToString()).IsEqualTo("https://wormhole.app/Ab3-_x#" + _secretKey);
        await Assert.That(link.ToUri().AbsoluteUri).IsEqualTo(link.ToString());
        await Assert.That(link).IsEqualTo(new WormholeLink("Ab3-_x", _secretKey));
    }

    /// <summary>
    /// Refuses text that is not a share link, without repeating it in the error.
    /// </summary>
    /// <param name="text">The text.</param>
    [Test]
    [Arguments("")]
    [Arguments("Ab3")]
    [Arguments("http://wormhole.app/Ab3#" + _secretKey)]
    [Arguments("https://wormhole.app:8443/Ab3#" + _secretKey)]
    [Arguments("https://example.com/Ab3#" + _secretKey)]
    [Arguments("https://wormhole.app/#" + _secretKey)]
    [Arguments("https://wormhole.app/a/b#" + _secretKey)]
    [Arguments("https://wormhole.app/Ab3")]
    [Arguments("https://wormhole.app/Ab3#tooshort")]
    [Arguments("https://wormhole.app/Ab3#" + _secretKey + "AA")]
    public async Task RefusesOtherTextAsync(string text)
    {
        await Assert.That(WormholeLink.TryParse(text, null, out _)).IsFalse();

        var exception = await Assert.That(() => WormholeLink.Parse(text)).Throws<FormatException>();
        await Assert.That(exception?.Message).DoesNotContain(_secretKey);
    }

    /// <summary>
    /// Refuses malformed parts.
    /// </summary>
    [Test]
    public async Task RefusesMalformedPartsAsync()
    {
        await Assert.That(() => new WormholeLink("a/b", _secretKey)).Throws<ArgumentException>();
        await Assert.That(() => new WormholeLink("Ab3", "short")).Throws<ArgumentException>();
        await Assert.That(() => new WormholeLink(" ", _secretKey)).Throws<ArgumentException>();
    }
}
