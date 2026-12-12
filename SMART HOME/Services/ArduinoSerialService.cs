using System;
using System.IO.Ports;

namespace SMART_HOME.Services
{
    public class ArduinoSerialService
    {
        private SerialPort _serialPort;
        public event Action<string> OnDataReceived;

        public bool Connect(string portName, int baudRate = 9600)
        {
            try
            {
                _serialPort = new SerialPort(portName, baudRate);
                _serialPort.DataReceived += (s, e) =>
                {
                    string data = _serialPort.ReadLine();
                    OnDataReceived?.Invoke(data.Trim());
                };
                _serialPort.Open();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void SendCommand(string command)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                _serialPort.WriteLine(command);
            }
        }

        public void Disconnect()
        {
            if (_serialPort != null && _serialPort.IsOpen)
                _serialPort.Close();
        }
    }
}