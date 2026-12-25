namespace LmpClient.Localization.Structures
{
    public class ConnectionWindowText
    {
        public string PlayerName { get; set; } = "Your name:";
        public string Name { get; set; } = "Name:";
        public string Address { get; set; } = "Address:";
        public string Port { get; set; } = "Port:";
        public string Password { get; set; } = "Password:";
        public string CustomServers { get; set; } = "Your servers:";

        public string Connect { get; set; } = "Connect";
        public string Settings { get; set; } = "Settings";
        public string Servers { get; set; } = "Public servers";
        public string Cancel { get; set; } = "Cancel";
        public string Add { get; set; } = "Add a server";
        public string NoServers { get; set; } = "To join a friend, add a server and write the address that the friend gave you.";
        public string NewServer { get; set; } = "My friend's server";
        public string ChooseName { get; set; } = "Write your name first. The others see it.";
        public string WrongName { get; set; } = "Use only the letters A to Z, digits, - and _ in the name.";
    }
}
