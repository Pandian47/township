namespace TownBuilder
{
    /// <summary>
    /// What the train is doing right now (what <see cref="TrainMover"/> shows). The rules and what is saved are the domain's
    /// <c>TrainPhase</c> (loading, away, collecting, turnaround); these states add the driving in between.
    /// <code>
    ///  WaitingForLoading -> Loading -> ReadyToSend --(Send)--> Departing -> Traveling -> Returning -> ArrivingAtStation
    ///        ^                                                                                              |
    ///        |                                                                                    WaitingForCollection
    ///  ReturningFromMountain &lt;- InsideTunnel &lt;- EnteringTunnel &lt;- DepartingToMountain &lt;--(all collected)--+
    /// </code>
    /// </summary>
    public enum TrainState
    {
        /// <summary>Standing at the platform with every crate still empty.</summary>
        WaitingForLoading,
        /// <summary>Standing at the platform, some crates are loaded.</summary>
        Loading,
        /// <summary>Standing at the platform, every crate is loaded.</summary>
        ReadyToSend,
        /// <summary>Driving forward along the railway out of sight.</summary>
        Departing,
        /// <summary>Away (out of sight) until the travel time is over.</summary>
        Traveling,
        /// <summary>Driving back along the same railway towards the station.</summary>
        Returning,
        /// <summary>The last stretch before the platform: slowing down to the stopping point.</summary>
        ArrivingAtStation,
        /// <summary>Standing at the platform with the rewards to collect.</summary>
        WaitingForCollection,
        /// <summary>Driving along the railway towards the mountain.</summary>
        DepartingToMountain,
        /// <summary>Going into the tunnel, wagon by wagon.</summary>
        EnteringTunnel,
        /// <summary>Completely inside the mountain (out of sight).</summary>
        InsideTunnel,
        /// <summary>The next train comes out of the tunnel and drives to the platform.</summary>
        ReturningFromMountain,
    }
}
