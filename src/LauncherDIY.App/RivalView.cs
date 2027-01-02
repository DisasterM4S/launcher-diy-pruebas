using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The next leader (or the League) of "Mi partida": how strong their team is and, only if the player asks, which one.
internal sealed class RivalView
{
    public sealed record Side(string Mystery, string Name, string Level, string Item, string Moves, ImageSource? Sprite);

    public sealed class Member(Side face) : INotifyPropertyChanged
    {
        private Side face = face;

        public Side Face
        {
            get => face;
            set
            {
                if (face == value) return;
                face = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Face)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class Rival : INotifyPropertyChanged, ICommand
    {
        private readonly AzaharRivals.Rival rival;
        private readonly string name;
        private readonly HashSet<int> revealed;

        internal Rival(AzaharRivals.Rival rival, string name, string title, string summary, HashSet<int> revealed)
        {
            this.rival = rival;
            this.name = name;
            this.revealed = revealed;
            Title = title;
            Summary = summary;
            Team = rival.Team.Select(member => new Member(SideOf(member))).ToList();
        }

        private bool Revealed => revealed.Contains(rival.Number);

        public string Title { get; }
        public string Summary { get; }
        public ICommand Toggle => this;
        public string ButtonText => Revealed ? "Ocultar equipo" : "Revelar equipo";
        public string ButtonName => $"{(Revealed ? "Ocultar" : "Revelar")} el equipo de {name}";
        public IReadOnlyList<Member> Team { get; }

        private Side SideOf(AzaharRivals.Member member) => Revealed
            ? new Side("", member.Name, $"Nv. {member.Level}", member.ItemName, string.Join("\n", member.MoveNames),
                EvolutionPage.Sprite(member.Species))
            : new Side("?", "", $"Nv. {member.Level}", "", "", null);

        public event PropertyChangedEventHandler? PropertyChanged;
        event EventHandler? ICommand.CanExecuteChanged { add { } remove { } }
        bool ICommand.CanExecute(object? parameter) => true;

        // One card after another, the strongest usually last.
        async void ICommand.Execute(object? parameter)
        {
            if (!revealed.Remove(rival.Number)) revealed.Add(rival.Number);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ButtonText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ButtonName)));
            for (var i = 0; i < Team.Count; i++)
            {
                if (i > 0 && Revealed && Motion.Enabled) await Task.Delay(140);
                Team[i].Face = SideOf(rival.Team[i]);
            }
        }
    }

    public RivalView(AzaharRun run, AzaharRivals all, HashSet<int> revealed)
    {
        var next = all.Next((byte)run.BadgeFlags, run.LeagueWon, run.Region);
        bool hisui = run.Region == AzaharRivals.Region.Hisui;
        Heading = hisui ? next is [{ Leader: false }] ? "El final de la historia" : "Próximo hito" : next.Count == 1 ? "Próximo líder" : "Liga Pokémon";
        var team = run.Team.Where(member => !member.Egg).Select(member => member.Level).ToList();
        Note = team.Count == 0 ? "" : team.Min() == team.Max() ? $"Tu equipo está al nivel {team.Max()}."
            : $"Tu equipo va del nivel {team.Min()} al {team.Max()}.";
        if (next.Count > 1 && run.Region == AzaharRivals.Region.Kalos) Note += " Puedes retar al Alto Mando en el orden que quieras.";
        Note = Note.Trim();
        // "Límite de nivel" without its own caps keeps the ones of the original game: the strongest of each leader.
        int? cap = !run.Capped ? null : run.LevelCap ?? (run.Badges < 8 ? all.All[run.Badges].Strongest : 100);
        Rivals = next.Select(rival =>
        {
            var name = AzaharRivals.Name(rival.Number, run.Region);
            // "Reglas de la Liga": three levels over the rival in each room.
            var limit = !rival.Leader && run.LeagueRules ? Math.Min(100, rival.Strongest + 3) : cap;
            var levels = rival.Weakest == rival.Strongest ? $"{(rival.Team.Count == 1 ? "" : "todos ")}al nivel {rival.Strongest}"
                : $"del nivel {rival.Weakest} al {rival.Strongest}";
            return new Rival(rival, name, $"{name} · {AzaharRivals.Place(rival.Number, run.Region)}",
                $"{(rival.Leader && !hisui ? $"{rival.Number}.ª medalla · " : "")}{rival.Team.Count} Pokémon, {levels}" +
                (limit is { } value ? $" · Tu tope: {value}" : ""), revealed);
        }).ToList();
    }

    public string Heading { get; }
    public string Note { get; }
    public IReadOnlyList<Rival> Rivals { get; }
}
