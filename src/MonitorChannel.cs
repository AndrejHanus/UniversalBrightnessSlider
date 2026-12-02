using System;
using System.Diagnostics;
using System.Threading;

namespace UniversalBrightnessSlider
{
    /// <summary>
    /// Owns one monitor and one worker thread. The interface thread only stores the newest wanted
    /// value and returns at once; the worker sends it to the monitor. Values that arrive while a
    /// command is still on its way replace each other, so the monitor always gets the latest one
    /// and nothing queues up.
    /// </summary>
    internal sealed class MonitorChannel
    {
        public readonly MonitorDevice Device;

        /// <summary>Wanted brightness in percent, as shown by the slider. Interface thread only.</summary>
        public int Value;

        /// <summary>Counts Set calls so that a late read-back cannot overwrite a newer value. Interface thread only.</summary>
        public int SetSeq;

        /// <summary>Called on the worker thread: channel, SetSeq at request time, percent read.</summary>
        public Action<MonitorChannel, int, int> ReadDone;

        /// <summary>Called on the worker thread after several failed writes in a row.</summary>
        public Action<MonitorChannel> Failed;

        private readonly object sync = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private Thread thread;
        private int pending = -1;
        private int refreshSeq = -1;
        private bool stop;
        private long lastCommandMs = -100000;

        public MonitorChannel(MonitorDevice device)
        {
            Device = device;
            Value = device.Supported ? device.Initial : -1;
        }

        public bool Supported
        {
            get { return Device.Supported; }
        }

        public void Start()
        {
            if (!Device.Supported || thread != null)
            {
                return;
            }
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = Program.AppId + " " + Device.Name;
            thread.Start();
        }

        /// <summary>Never blocks. Interface thread only.</summary>
        public void Set(int percent)
        {
            if (!Device.Supported)
            {
                return;
            }
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            Value = percent;
            SetSeq++;
            lock (sync)
            {
                pending = percent;
            }
            wake.Set();
        }

        /// <summary>Asks the worker to read the real value from the monitor. Interface thread only.</summary>
        public void RequestRefresh()
        {
            if (!Device.Supported)
            {
                return;
            }
            lock (sync)
            {
                refreshSeq = SetSeq;
            }
            wake.Set();
        }

        /// <summary>Stops the worker and releases the monitor. Call from a background thread.</summary>
        public void Stop()
        {
            lock (sync)
            {
                stop = true;
            }
            wake.Set();
            Thread t = thread;
            if (t != null && t != Thread.CurrentThread)
            {
                t.Join(800);
            }
            try
            {
                Device.Dispose();
            }
            catch (Exception)
            {
            }
        }

        private void Run()
        {
            int lastWritten = -1;
            int failures = 0;
            while (true)
            {
                wake.WaitOne();
                while (true)
                {
                    int value;
                    int refresh;
                    lock (sync)
                    {
                        if (stop)
                        {
                            return;
                        }
                        value = pending;
                        pending = -1;
                        refresh = refreshSeq;
                        if (value < 0)
                        {
                            refreshSeq = -1;
                        }
                    }

                    if (value >= 0)
                    {
                        if (value == lastWritten)
                        {
                            continue;
                        }
                        WaitGap();
                        // A newer value may have arrived during the pause; send that one instead.
                        lock (sync)
                        {
                            if (stop)
                            {
                                return;
                            }
                            if (pending >= 0)
                            {
                                value = pending;
                                pending = -1;
                            }
                        }
                        bool ok = SafeWrite(value);
                        if (!ok)
                        {
                            Thread.Sleep(80);
                            ok = SafeWrite(value);
                        }
                        lastCommandMs = clock.ElapsedMilliseconds;
                        if (ok)
                        {
                            lastWritten = value;
                            failures = 0;
                        }
                        else
                        {
                            lastWritten = -1;
                            failures++;
                            if (failures == 3)
                            {
                                Log.Write("Monitor stopped answering: " + Device.Name);
                                Action<MonitorChannel> failed = Failed;
                                if (failed != null)
                                {
                                    failed(this);
                                }
                            }
                        }
                        continue;
                    }

                    if (refresh >= 0)
                    {
                        WaitGap();
                        int read = SafeRead();
                        lastCommandMs = clock.ElapsedMilliseconds;
                        if (read >= 0)
                        {
                            lastWritten = read;
                            Action<MonitorChannel, int, int> done = ReadDone;
                            if (done != null)
                            {
                                done(this, refresh, read);
                            }
                        }
                        continue;
                    }
                    break;
                }
            }
        }

        private void WaitGap()
        {
            long wait = Device.MinGapMs - (clock.ElapsedMilliseconds - lastCommandMs);
            if (wait > 0)
            {
                Thread.Sleep((int)wait);
            }
        }

        private bool SafeWrite(int percent)
        {
            try
            {
                return Device.Write(percent);
            }
            catch (Exception ex)
            {
                Log.Error("Write " + Device.Name, ex);
                return false;
            }
        }

        private int SafeRead()
        {
            try
            {
                return Device.Read();
            }
            catch (Exception ex)
            {
                Log.Error("Read " + Device.Name, ex);
                return -1;
            }
        }
    }
}
