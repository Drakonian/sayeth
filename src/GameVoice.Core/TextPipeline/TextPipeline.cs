namespace GameVoice.Core.TextPipeline;

public class TextPipeline
{
    private readonly List<ITextProcessor> _processors;

    public TextPipeline(IEnumerable<ITextProcessor> processors)
    {
        _processors = processors.ToList();
    }

    public TextPipeline(params ITextProcessor[] processors)
    {
        _processors = processors.ToList();
    }

    public string Process(string input)
    {
        var result = input;
        foreach (var processor in _processors)
        {
            result = processor.Process(result);
        }
        return result;
    }
}
