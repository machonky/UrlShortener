namespace UrlShortener.WebApi.Services;

public class RandomTextGenerator
{
    private readonly Random random = new();
    private readonly int length;

    public string Generate(string charset) 
        => new(Enumerable.Repeat(charset, length).Select(s => s[random.Next(s.Length)]).ToArray());

    public ValueTask<string> GenerateAsync(string charset) 
        => ValueTask.FromResult<string>(Generate(charset));


    public RandomTextGenerator(int length) => this.length = length;
}
