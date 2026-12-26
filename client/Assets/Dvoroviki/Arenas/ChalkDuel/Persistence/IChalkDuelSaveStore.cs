#nullable enable

namespace Dvoroviki.Arenas.ChalkDuel
{
    public interface IChalkDuelSaveStore
    {
        bool TryRead(out string? json);
        void Write(string json);
        void Delete();
    }
}
