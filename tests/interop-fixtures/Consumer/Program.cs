using DSharp.ManagedProbe;

var result = Operations.Add(19, 23);
Console.WriteLine(result);
return result == 42 ? 0 : 1;
