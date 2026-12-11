namespace DeliveryRider
{
    // The opening's sounds, at the moments PoseStreet and PoseRoom show (tried out in Tools/IncidentViewer/intro.html).
    public sealed partial class DebtPrologue
    {
        // Not static: static values of the other file may be set later than this one's.
        private readonly CinematicSounds sounds = new CinematicSounds(
            (Yells[0], "opening_yell"), (Yells[0], "opening_pigeons"), (Yells[1], "opening_yell_2"), (Yells[2], "opening_yell"),
            (FirstStomps[0], "opening_stomp"), (FirstStomps[1], "opening_stomp"), (FirstStomps[2], "opening_stomp"), (Slam[0], "opening_boom"),
            // The receipt unrolls while its amount counts up.
            (5.8f, "opening_paper"), (5.95f, "opening_paper"), (5.98f, "opening_count"), (6.1f, "opening_paper"), (6.14f, "opening_count"),
            (6.25f, "opening_paper"), (6.3f, "opening_count"), (6.4f, "opening_paper"), (6.46f, "opening_count"), (6.55f, "opening_paper"),
            (6.62f, "opening_count"), (6.78f, "opening_count"), (6.94f, "opening_count"), (7.08f, "opening_count"),
            (8.65f, "opening_alarm"), (11.1f, "opening_piggy"), (12.3f, "opening_coin"), (Outburst[0], "opening_shout"), (14.15f, "opening_shine"),
            (Wear + .45f, "opening_bag_lift"), (Loaded[0], "opening_bag_on"), (18.5f, "opening_proud"), (19.2f, "opening_door"), (19.34f, "opening_run")) { Volume = .5f };
    }
}
