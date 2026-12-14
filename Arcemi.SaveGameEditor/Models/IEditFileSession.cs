using Arcemi.Models;
using System;
using System.Threading.Tasks;

namespace Arcemi.SaveGameEditor.Models
{
    public class EditFileSessionOpenedArgs
    {
        public EditFileSessionOpenedArgs(IGameAccessor game, SaveFileLocation location)
        {
            Game = game;
            Location = location;
        }

        public IGameAccessor Game { get; }
        public SaveFileLocation Location { get; }
    }
    public interface IEditFileSession
    {
        event EventHandler<EditFileSessionOpenedArgs> Opened;

        bool IsOpen { get; }
        bool CanEdit { get; }
        PlayerModel Player { get; }
        SaveFileLocation Location { get; }
        string BackupPath { get; }
        IGameAccessor Game { get; }

        Task OpenBackupAsync(SaveFileLocation loc);
        Task OpenAsync(string path, string originalPath = null);
        Task RestoreAsync();
        void Save(SaveFileLocation location);
    }
}