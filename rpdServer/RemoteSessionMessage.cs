/*
    Based on Myrtille: A native HTML4/5 Remote Desktop Protocol client.
    Copyright(c) 2014-2021 Cedric Coste
    Licensed under the Apache License, Version 2.0
*/

namespace rpdServer
{
    public enum MessageType
    {
        Connected = 0,
        Disconnected = 1,
        PageReload = 2,
        RemoteClipboard = 3,
        TerminalOutput = 4,
        PrintJob = 5,
        Ack = 6,
        LocalActivity = 7
    }

    public class RemoteSessionMessage
    {
        public MessageType Type;
        public string Text;

        public string ToJson()
        {
            return Newtonsoft.Json.JsonConvert.SerializeObject(this);
        }
    }
}
