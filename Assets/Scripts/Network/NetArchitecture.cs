namespace AncientTree.Network
{
    /// <summary>Which network architecture this build of the game uses.</summary>
    public enum ArchitectureMode
    {
        /// <summary>A separate server program runs the game; nobody plays on it. Players join it by IP and port.</summary>
        Dedicated,
        /// <summary>One player presses Start Host: their game is the server and a player at the same time.</summary>
        Listen
    }

    /// <summary>
    /// The one switch between the two versions of the project.
    /// Branch <c>dedicated</c> sets <see cref="Mode"/> to Dedicated, branch <c>listen</c> sets it to Listen.
    /// Rules, scene and game code are the same in both; only the network roles differ.
    /// </summary>
    public static class NetArchitecture
    {
        public const ArchitectureMode Mode = ArchitectureMode.Dedicated;

        public static bool IsDedicated => Mode == ArchitectureMode.Dedicated;
        public static bool IsListen => Mode == ArchitectureMode.Listen;

        /// <summary>Default port of the game server (Tugboat / UDP).</summary>
        public const ushort DefaultPort = 7790; // 7777 is often taken on Windows (it failed to bind on the dev PC)

        /// <summary>Players needed to start a match on the dedicated server.</summary>
        public const int DedicatedPlayers = 2;
    }
}
