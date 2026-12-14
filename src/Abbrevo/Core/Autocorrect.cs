namespace Abbrevo.Core;

/// <summary>
/// Optional built-in typo list (common English misspellings → correct spelling). Off by default.
/// Corrections match any case and keep yours (Teh → The). Your own snippet with the same abbreviation wins.
/// </summary>
public static class Autocorrect
{
    public const string Folder = "Autocorrect";

    private const string Pairs =
        "abbout=about|abotu=about|abscence=absence|accesories=accessories|accidentaly=accidentally|accomodate=accommodate|" +
        "accross=across|acheive=achieve|acknowlege=acknowledge|acommodate=accommodate|adress=address|agian=again|" +
        "agressive=aggressive|alot=a lot|allready=already|alwasy=always|amke=make|andthe=and the|apparantly=apparently|" +
        "appearence=appearance|aquire=acquire|arguement=argument|assistent=assistant|athe=the|availible=available|" +
        "awya=away|becasue=because|becuase=because|begining=beginning|beleive=believe|belive=believe|buisness=business|" +
        "calender=calendar|catagory=category|cemetary=cemetery|changable=changeable|cheif=chief|collegue=colleague|" +
        "comming=coming|commitee=committee|completly=completely|concious=conscious|copmany=company|cosnider=consider|" +
        "curiousity=curiosity|definately=definitely|definitly=definitely|dependant=dependent|desicion=decision|" +
        "diffrent=different|dilema=dilemma|dissapoint=disappoint|doesnt=doesn't|dont=don't|embarass=embarrass|" +
        "enviroment=environment|existance=existence|experiance=experience|familar=familiar|finaly=finally|" +
        "foriegn=foreign|foward=forward|freind=friend|fromt he=from the|goverment=government|gaurd=guard|happend=happened|" +
        "harrass=harass|hte=the|ihave=I have|immediatly=immediately|independant=independent|infomation=information|" +
        "intrest=interest|isnt=isn't|knowlege=knowledge|liason=liaison|libary=library|lisence=licence|maintainance=maintenance|" +
        "managment=management|mispell=misspell|neccessary=necessary|necesary=necessary|nieghbor=neighbour|noticable=noticeable|" +
        "occassion=occasion|occured=occurred|occurence=occurrence|ocurred=occurred|oppurtunity=opportunity|paralel=parallel|" +
        "persistant=persistent|posession=possession|potatos=potatoes|preceed=precede|prefered=preferred|presense=presence|" +
        "probaly=probably|publically=publicly|questionaire=questionnaire|realy=really|recieve=receive|recieved=received|" +
        "recomend=recommend|refered=referred|relevent=relevant|remeber=remember|repitition=repetition|resistence=resistance|" +
        "responsability=responsibility|seperate=separate|seperately=separately|shoudl=should|similiar=similar|sincerly=sincerely|" +
        "speach=speech|succesful=successful|sucess=success|supercede=supersede|suprise=surprise|teh=the|tehy=they|thier=their|" +
        "threshhold=threshold|tihs=this|tommorow=tomorrow|tomorow=tomorrow|tounge=tongue|truely=truly|twelth=twelfth|" +
        "tyrany=tyranny|untill=until|usualy=usually|wasnt=wasn't|wierd=weird|whcih=which|wich=which|wiht=with|wont=won't|" +
        "woudl=would|writting=writing|yeild=yield|youre=you're";

    private static List<(string Typo, string Fix)>? _list;

    public static IReadOnlyList<(string Typo, string Fix)> List => _list ??= Pairs.Split('|')
        .Select(p => p.Split('=')).Where(p => p.Length == 2 && !p[0].Contains(' '))
        .Select(p => (p[0], p[1])).ToList();

    /// <summary>The list as read-only snippets (same shape as team snippets).</summary>
    public static List<Snippet> Snippets() => List.Select(p => new Snippet
    {
        Abbreviation = p.Typo, Text = p.Fix, Folder = Folder, Description = "Autocorrect",
        CaseSensitive = false, AdaptCase = true, Raw = true, Shared = true, Id = "autocorrect:" + p.Typo,
    }).ToList();
}

/// <summary>
/// Opt-in word completion: learns longer words you type (memory only) and offers to finish them.
/// Feed characters as they're typed; <see cref="Suggestion"/> holds the rest of the word to insert, if any.
/// </summary>
public sealed class WordCompleter
{
    public const int MinWord = 7, MinPrefix = 3, MinRemainder = 3, MaxWords = 2000, MinSeen = 2;
    private readonly System.Text.StringBuilder _word = new();
    private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _order = new();

    /// <summary>Remaining letters to type to complete the current word, or null.</summary>
    public string? Suggestion { get; private set; }
    /// <summary>The whole word being suggested (for display).</summary>
    public string? Word { get; private set; }

    public void Learn(string word)
    {
        if (word.Length < MinWord || word.Length > 40 || !word.All(char.IsLetter)) return;
        _seen.TryGetValue(word, out int n);
        if (n == 0)
        {
            _order.AddLast(word);
            if (_order.Count > MaxWords) { _seen.Remove(_order.First!.Value); _order.RemoveFirst(); }
        }
        _seen[word] = n + 1;
    }

    /// <summary>Returns true when the suggestion changed.</summary>
    public bool Feed(char c)
    {
        var before = Suggestion;
        if (c == '\b') { if (_word.Length > 0) _word.Length--; }
        else if (char.IsLetter(c)) _word.Append(c);
        else { if (_word.Length > 0) Learn(_word.ToString()); _word.Clear(); }
        Update();
        return before != Suggestion;
    }

    /// <summary>Caret moved or the suggestion was used: start a new word.</summary>
    public bool Reset()
    {
        var had = Suggestion != null;
        _word.Clear();
        Suggestion = Word = null;
        return had;
    }

    /// <summary>Call after inserting the suggestion: counts the word and starts over.</summary>
    public void Accepted()
    {
        if (Word != null) Learn(Word);
        Reset();
    }

    public void Forget() { _seen.Clear(); _order.Clear(); Reset(); }

    private void Update()
    {
        Suggestion = Word = null;
        if (_word.Length < MinPrefix) return;
        var prefix = _word.ToString();
        var best = _seen.Where(kv => kv.Value >= MinSeen && kv.Key.Length - prefix.Length >= MinRemainder
                                     && kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key.Length).Select(kv => kv.Key).FirstOrDefault();
        if (best == null) return;
        var rest = best[prefix.Length..];
        // follow the case the user is typing: "ENVIR" → "ONMENT"
        if (prefix.Length > 1 && prefix.All(char.IsUpper)) rest = rest.ToUpperInvariant();
        Word = prefix + rest;
        Suggestion = rest;
    }
}
