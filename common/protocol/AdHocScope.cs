using System;
using org.unirail.Meta;

namespace org.unirail.AdHocScope
{
    /** packs
        <see cref='Acquire'/>Ġ
        <see cref='Action'/>Ī
        <see cref='ActualFrequency'/>ŢĀ
        <see cref='ActualFrequency32'/>ţĀ
        <see cref='AutoSet'/>Ĺ                                6
        <see cref='AutoZero'/>ĺ                               4
        <see cref='BasicAcquire'/>ŦĀ
        <see cref='BasicTriggerMode'/>ũĀ
        <see cref='Beep'/>Ľ                                   9
        <see cref='Block'/>ċ
        <see cref='Capture'/>č                                9
        <see cref='CaptureData'/>ĸ                            3
        <see cref='CaptureEntry'/>Ķ
        <see cref='CaptureNumber'/>Ĝ
        <see cref='CapturePosition'/>ş
        <see cref='Captures'/>ķ                               1
        <see cref='Channel'/>ą                                4
        <see cref='ChannelSpec'/>Ā
        <see cref='CounterReading'/>ĕ                         16
        <see cref='Coupling'/>Ğ
        <see cref='CouplingAcDc'/>ůĀ
        <see cref='CouplingDcAc'/>ūĀ
        <see cref='DeleteCapture'/>ŀ                          12
        <see cref='Do'/>ě
        <see cref='Done'/>ĭ                                   1
        <see cref='DSO150.Calibration'/>Ǯ                     9
        <see cref='DSO150.Coupling'/>ƴĀ
        <see cref='DSO150.Frame'/>ǰ                           11
        <see cref='DSO150.Generator'/>Ǭ                       7
        <see cref='DSO150.Horizontal'/>ǩ                      4
        <see cref='DSO150.Info'/>ǯ                            10
        <see cref='DSO150.Info.Board'/>ƷĀ
        <see cref='DSO150.Info.Panel'/>ƸĀ
        <see cref='DSO150.Key'/>ƶĀ
        <see cref='DSO150.LineSpeed'/>ǵ                       16
        <see cref='DSO150.PressKey'/>Ǵ                        15
        <see cref='DSO150.Problem'/>ǳ                         14
        <see cref='DSO150.Problem.Code'/>ƹĀ
        <see cref='DSO150.Samples'/>ǲ                         13
        <see cref='DSO150.StreamScale'/>Ǳ                     12
        <see cref='DSO150.Subscription'/>ǭ                    8
        <see cref='DSO150.Trigger'/>ǫ                         6
        <see cref='DSO150.TriggerMode'/>ƵĀ
        <see cref='DSO150.Vertical'/>Ǫ                        5
        <see cref='DSO5012H.Calibration'/>Ʒ                   4
        <see cref='DSO5012H.Frame'/>ƻ                         9
        <see cref='DSO5012H.Health'/>ƺ                        8
        <see cref='DSO5012H.Horizontal'/>Ƴ                    0
        <see cref='DSO5012H.Info'/>ƹ                          7
        <see cref='DSO5012H.Panel'/>ƶ                         3
        <see cref='DSO5012H.Problem'/>ƽ                       11
        <see cref='DSO5012H.Problem.Code'/>ƢĀ
        <see cref='DSO5012H.ReadMemory'/>ƾ                    12
        <see cref='DSO5012H.Samples'/>Ƽ                       10
        <see cref='DSO5012H.Scale'/>Ʋ
        <see cref='DSO5012H.Subscription'/>Ƹ                  6
        <see cref='DSO5012H.TimeDiv'/>ơĀ
        <see cref='DSO5012H.Trigger'/>Ƶ                       2
        <see cref='DSO5012H.Vertical'/>ƴ                      1
        <see cref='DSO5012H.VoltsDiv'/>ƠĀ
        <see cref='DSO510.Acquisition'/>ǀ
        <see cref='DSO510.AutoOff'/>ƨĀ
        <see cref='DSO510.Done'/>Ǒ                            27
        <see cref='DSO510.Done.Action'/>ƫĀ
        <see cref='DSO510.Extremes'/>ǌ
        <see cref='DSO510.Frame'/>Ǌ                           23
        <see cref='DSO510.Generator'/>Ǆ                       16
        <see cref='DSO510.Health'/>ǉ                          22
        <see cref='DSO510.Horizontal'/>ǁ                      13
        <see cref='DSO510.Info'/>ǈ                            21
        <see cref='DSO510.Key'/>ƪĀ
        <see cref='DSO510.Levels'/>Ǎ
        <see cref='DSO510.Logic'/>ǆ                           19
        <see cref='DSO510.Measurement'/>ƧĀ
        <see cref='DSO510.Measurements'/>ǎ                    24
        <see cref='DSO510.Memory'/>Ǖ                          0
        <see cref='DSO510.Memory.Wheel'/>ƮĀ
        <see cref='DSO510.Network'/>ǒ                         28
        <see cref='DSO510.Network.Link'/>ƬĀ
        <see cref='DSO510.Pair'/>Ǚ                            34
        <see cref='DSO510.Paired'/>Ǔ                          29
        <see cref='DSO510.Panel'/>ǅ                           18
        <see cref='DSO510.PressKey'/>ǖ                        31
        <see cref='DSO510.Problem'/>ǔ                         30
        <see cref='DSO510.Problem.Code'/>ƭĀ
        <see cref='DSO510.Samples'/>ǐ                         26
        <see cref='DSO510.Scale'/>ƿ
        <see cref='DSO510.ScreenView'/>ƦĀ
        <see cref='DSO510.Smoothing'/>ƤĀ
        <see cref='DSO510.StreamRate'/>ƩĀ
        <see cref='DSO510.StreamScale'/>Ǐ                     25
        <see cref='DSO510.Subscription'/>Ǉ                    20
        <see cref='DSO510.TimeDiv'/>ƣĀ
        <see cref='DSO510.Timing'/>ǋ
        <see cref='DSO510.Trigger'/>ǃ                         15
        <see cref='DSO510.Unpair'/>ǚ                          35
        <see cref='DSO510.UpdateFirmware'/>Ǘ                  32
        <see cref='DSO510.UpdatePage'/>ǘ                      33
        <see cref='DSO510.Vertical'/>ǂ                        14
        <see cref='DSO510.Waveform'/>ƥĀ
        <see cref='DSOTC3.Button'/>ƱĀ
        <see cref='DSOTC3.Frame'/>Ǣ                           7
        <see cref='DSOTC3.Generator'/>Ǟ                       3
        <see cref='DSOTC3.Horizontal'/>ǜ                      1
        <see cref='DSOTC3.Info'/>ǟ                            4
        <see cref='DSOTC3.Lost'/>Ǥ                            9
        <see cref='DSOTC3.Press'/>ǧ                           12
        <see cref='DSOTC3.Problem'/>ǥ                         10
        <see cref='DSOTC3.Problem.Code'/>ƳĀ
        <see cref='DSOTC3.Roll'/>ǣ                            8
        <see cref='DSOTC3.Screen'/>ưĀ
        <see cref='DSOTC3.Status'/>Ǡ                          5
        <see cref='DSOTC3.Subscription'/>Ǧ                    11
        <see cref='DSOTC3.Tester'/>ǡ                          6
        <see cref='DSOTC3.TimeDiv'/>ƯĀ
        <see cref='DSOTC3.Trigger'/>ǝ                         2
        <see cref='DSOTC3.Vertical'/>Ǜ                        0
        <see cref='DSOTC3.Wave'/>ƲĀ
        <see cref='DSOTC3.WriteTester'/>Ǩ                     13
        <see cref='Edge'/>ŪĀ
        <see cref='EdgeBoth'/>ŬĀ
        <see cref='Fault'/>ī
        <see cref='Features'/>ħ
        <see cref='FileNumber'/>ŤĀ
        <see cref='FNIRSI1013D.AdcCore'/>Ƕ
        <see cref='FNIRSI1013D.Arm'/>đĀ                       30
        <see cref='FNIRSI1013D.Capture'/>Ǹ
        <see cref='FNIRSI1013D.Channel'/>Ǻ                    8
        <see cref='FNIRSI1013D.ChannelName'/>ƺĀ
        <see cref='FNIRSI1013D.Counter'/>ĀĀ                   14
        <see cref='FNIRSI1013D.CounterGate'/>ǇĀ
        <see cref='FNIRSI1013D.CounterSetup'/>ÿĀ              13
        <see cref='FNIRSI1013D.CounterSource'/>ǈĀ
        <see cref='FNIRSI1013D.DeleteFile'/>ĘĀ                37
        <see cref='FNIRSI1013D.Done'/>ďĀ                      28
        <see cref='FNIRSI1013D.Done.Action'/>ǊĀ
        <see cref='FNIRSI1013D.EnterFel'/>ĜĀ                  41
        <see cref='FNIRSI1013D.FileData'/>ČĀ                  25
        <see cref='FNIRSI1013D.FileEntry'/>ĆĀ
        <see cref='FNIRSI1013D.Files'/>ċĀ                     24
        <see cref='FNIRSI1013D.Filter'/>ƿĀ
        <see cref='FNIRSI1013D.Folder'/>ǉĀ
        <see cref='FNIRSI1013D.Frame'/>ǹ                      2
        <see cref='FNIRSI1013D.Generator'/>Ǿ                  12
        <see cref='FNIRSI1013D.GetReport'/>ĚĀ                 39
        <see cref='FNIRSI1013D.Health'/>ĈĀ                    22
        <see cref='FNIRSI1013D.Horizontal'/>ǻ                 9
        <see cref='FNIRSI1013D.Info'/>ćĀ                      21
        <see cref='FNIRSI1013D.InputMode'/>ƼĀ
        <see cref='FNIRSI1013D.Layout'/>ǄĀ
        <see cref='FNIRSI1013D.ListFiles'/>ĖĀ                 35
        <see cref='FNIRSI1013D.Origin'/>ǅĀ
        <see cref='FNIRSI1013D.Panel'/>āĀ                     15
        <see cref='FNIRSI1013D.Probe'/>ƽĀ
        <see cref='FNIRSI1013D.Problem'/>ĐĀ                   29
        <see cref='FNIRSI1013D.Problem.Code'/>ǋĀ
        <see cref='FNIRSI1013D.ReadFile'/>ėĀ                  36
        <see cref='FNIRSI1013D.ReadSegment'/>ĒĀ               31
        <see cref='FNIRSI1013D.Report'/>ĎĀ                    27
        <see cref='FNIRSI1013D.SavePicture'/>ĔĀ               33
        <see cref='FNIRSI1013D.SaveWaveform'/>ĕĀ              34
        <see cref='FNIRSI1013D.Scaling'/>Ƿ
        <see cref='FNIRSI1013D.Screen'/>čĀ                    26
        <see cref='FNIRSI1013D.Segment'/>ĊĀ
        <see cref='FNIRSI1013D.Segments'/>ĉĀ                  23
        <see cref='FNIRSI1013D.Sequence'/>ǽ                   11
        <see cref='FNIRSI1013D.SequenceMode'/>ǃĀ
        <see cref='FNIRSI1013D.SetClock'/>ęĀ                  38
        <see cref='FNIRSI1013D.StreamData'/>ĂĀ                16
        <see cref='FNIRSI1013D.StreamEnd'/>ĄĀ                 19
        <see cref='FNIRSI1013D.StreamFormat'/>ǆĀ
        <see cref='FNIRSI1013D.StreamInfo'/>ăĀ                18
        <see cref='FNIRSI1013D.StreamStart'/>ēĀ               32
        <see cref='FNIRSI1013D.Subscription'/>ąĀ              20
        <see cref='FNIRSI1013D.TimeDiv'/>ƾĀ
        <see cref='FNIRSI1013D.Trigger'/>Ǽ                    10
        <see cref='FNIRSI1013D.TriggerMode'/>ǁĀ
        <see cref='FNIRSI1013D.TriggerSource'/>ǀĀ
        <see cref='FNIRSI1013D.TriggerType'/>ǂĀ
        <see cref='FNIRSI1013D.UpdateFirmware'/>ěĀ            40
        <see cref='FNIRSI1013D.VoltsDiv'/>ƻĀ
        <see cref='FNIRSI2C23T.DeviceMode'/>ǖĀ
        <see cref='FNIRSI2C23T.Display'/>ǏĀ
        <see cref='FNIRSI2C23T.Done'/>ĬĀ                      27
        <see cref='FNIRSI2C23T.Done.Action'/>ǜĀ
        <see cref='FNIRSI2C23T.FmSource'/>ǒĀ
        <see cref='FNIRSI2C23T.Frame'/>ĦĀ                     21
        <see cref='FNIRSI2C23T.Generator'/>ġĀ                 15
        <see cref='FNIRSI2C23T.Health'/>ĥĀ                    20
        <see cref='FNIRSI2C23T.Horizontal'/>ğĀ                13
        <see cref='FNIRSI2C23T.Info'/>ĤĀ                      19
        <see cref='FNIRSI2C23T.Key'/>ǙĀ
        <see cref='FNIRSI2C23T.Meter'/>ĢĀ                     16
        <see cref='FNIRSI2C23T.MeterMode'/>ǓĀ
        <see cref='FNIRSI2C23T.MeterReading'/>ĨĀ              23
        <see cref='FNIRSI2C23T.MeterState'/>ǕĀ
        <see cref='FNIRSI2C23T.Panel'/>ģĀ                     18
        <see cref='FNIRSI2C23T.PressKey'/>ĮĀ                  29
        <see cref='FNIRSI2C23T.Problem'/>ĭĀ                   28
        <see cref='FNIRSI2C23T.Problem.Code'/>ǝĀ
        <see cref='FNIRSI2C23T.Roll'/>ħĀ                      22
        <see cref='FNIRSI2C23T.Scale'/>ĝĀ
        <see cref='FNIRSI2C23T.Screenshot'/>įĀ                30
        <see cref='FNIRSI2C23T.ScreenshotSaved'/>ĪĀ           25
        <see cref='FNIRSI2C23T.SleepAfter'/>ǘĀ
        <see cref='FNIRSI2C23T.StartScreen'/>ǗĀ
        <see cref='FNIRSI2C23T.SweepMode'/>ǑĀ
        <see cref='FNIRSI2C23T.TimeDiv'/>ǍĀ
        <see cref='FNIRSI2C23T.Trigger'/>ĠĀ                   14
        <see cref='FNIRSI2C23T.TriggerMode'/>ǎĀ
        <see cref='FNIRSI2C23T.Unit'/>ǔĀ
        <see cref='FNIRSI2C23T.UpdateFirmware'/>İĀ            31
        <see cref='FNIRSI2C23T.UpdateStatus'/>ĩĀ              24
        <see cref='FNIRSI2C23T.UpdateStatus.Error'/>ǛĀ
        <see cref='FNIRSI2C23T.UpdateStatus.State'/>ǚĀ
        <see cref='FNIRSI2C23T.Vertical'/>ĞĀ                  5
        <see cref='FNIRSI2C23T.VoltsDiv'/>ǌĀ
        <see cref='FNIRSI2C23T.Waveform'/>ǐĀ
        <see cref='FNIRSI2C23T.ZeroDone'/>īĀ                  26
        <see cref='FNIRSI2C53T.AcquireMode'/>ǠĀ
        <see cref='FNIRSI2C53T.Acquisition'/>ĳĀ
        <see cref='FNIRSI2C53T.AutoOff'/>ǩĀ
        <see cref='FNIRSI2C53T.Backlight'/>ĻĀ                 12
        <see cref='FNIRSI2C53T.Bars'/>ǫĀ
        <see cref='FNIRSI2C53T.Calibration'/>ǟĀ
        <see cref='FNIRSI2C53T.DeviceMode'/>ǥĀ
        <see cref='FNIRSI2C53T.Done'/>ŁĀ                      19
        <see cref='FNIRSI2C53T.Done.Action'/>ǯĀ
        <see cref='FNIRSI2C53T.FirmwareSlots'/>ŀĀ             18
        <see cref='FNIRSI2C53T.Frame'/>ľĀ                     15
        <see cref='FNIRSI2C53T.Generator'/>ķĀ                 25
        <see cref='FNIRSI2C53T.GeneratorWave'/>ĸĀ             6
        <see cref='FNIRSI2C53T.Health'/>ĽĀ                    14
        <see cref='FNIRSI2C53T.Horizontal'/>ĴĀ                1
        <see cref='FNIRSI2C53T.Info'/>ļĀ                      13
        <see cref='FNIRSI2C53T.InputKind'/>ǞĀ
        <see cref='FNIRSI2C53T.InstallFirmware'/>ņĀ           24
        <see cref='FNIRSI2C53T.Key'/>ǬĀ
        <see cref='FNIRSI2C53T.MathOp'/>ǧĀ
        <see cref='FNIRSI2C53T.Meter'/>ĹĀ                     10
        <see cref='FNIRSI2C53T.MeterAutoSelect'/>ŃĀ           21
        <see cref='FNIRSI2C53T.MeterMode'/>ǢĀ
        <see cref='FNIRSI2C53T.MeterReading'/>ĿĀ              16
        <see cref='FNIRSI2C53T.MeterReading.Result'/>ǮĀ
        <see cref='FNIRSI2C53T.MeterView'/>ǣĀ
        <see cref='FNIRSI2C53T.Panel'/>ĺĀ                     11
        <see cref='FNIRSI2C53T.PressKey'/>ńĀ                  22
        <see cref='FNIRSI2C53T.Problem'/>łĀ                   20
        <see cref='FNIRSI2C53T.Problem.Code'/>ǰĀ
        <see cref='FNIRSI2C53T.Scale'/>ĲĀ
        <see cref='FNIRSI2C53T.ScopeView'/>ǦĀ
        <see cref='FNIRSI2C53T.Slot'/>ǭĀ
        <see cref='FNIRSI2C53T.StartupMode'/>ǪĀ
        <see cref='FNIRSI2C53T.Theme'/>ǨĀ
        <see cref='FNIRSI2C53T.Trigger'/>ĶĀ                   3
        <see cref='FNIRSI2C53T.Unit'/>ǤĀ
        <see cref='FNIRSI2C53T.UpdateFirmware'/>ŅĀ            23
        <see cref='FNIRSI2C53T.Vertical'/>ĵĀ                  2
        <see cref='FNIRSI2C53T.Waveform'/>ǡĀ
        <see cref='Force'/>ı                                  1
        <see cref='ForceTrigger'/>Į                           2
        <see cref='Generator'/>ć                              6
        <see cref='GeneratorSpec'/>ā
        <see cref='GetState'/>ę                               17
        <see cref='Hantek2xx2.Acquisition'/>ǻĀ
        <see cref='Hantek2xx2.Average'/>ǺĀ
        <see cref='Hantek2xx2.ChannelId'/>ǱĀ
        <see cref='Hantek2xx2.Coupling'/>ǲĀ
        <see cref='Hantek2xx2.CursorMode'/>Ăā
        <see cref='Hantek2xx2.Diagnostics'/>řĀ                22
        <see cref='Hantek2xx2.Done'/>ŚĀ                       23
        <see cref='Hantek2xx2.Done.Action'/>Ćā
        <see cref='Hantek2xx2.Frame'/>ŔĀ                      18
        <see cref='Hantek2xx2.Generator'/>ŌĀ                  9
        <see cref='Hantek2xx2.GetDiagnostics'/>ŠĀ             29
        <see cref='Hantek2xx2.Health'/>ŒĀ                     15
        <see cref='Hantek2xx2.Horizontal'/>ŉĀ                 1
        <see cref='Hantek2xx2.Info'/>őĀ                       14
        <see cref='Hantek2xx2.Info.Reset'/>Ąā
        <see cref='Hantek2xx2.Key'/>Āā
        <see cref='Hantek2xx2.Meter'/>ŎĀ                      11
        <see cref='Hantek2xx2.MeterFunction'/>ǾĀ
        <see cref='Hantek2xx2.MeterReading'/>ŖĀ               20
        <see cref='Hantek2xx2.MeterReading.Statistics'/>ŗĀ
        <see cref='Hantek2xx2.MeterReading.Status'/>ąā
        <see cref='Hantek2xx2.MeterUnit'/>ÿā
        <see cref='Hantek2xx2.Panel'/>ŏĀ                      12
        <see cref='Hantek2xx2.Persistence'/>āā
        <see cref='Hantek2xx2.PressKey'/>şĀ                   28
        <see cref='Hantek2xx2.Probe'/>ǳĀ
        <see cref='Hantek2xx2.Problem'/>śĀ                    24
        <see cref='Hantek2xx2.Problem.Code'/>ćā
        <see cref='Hantek2xx2.RateLimit'/>ǸĀ
        <see cref='Hantek2xx2.ReadZeroInterleave'/>ŞĀ         27
        <see cref='Hantek2xx2.Screen'/>ǼĀ
        <see cref='Hantek2xx2.ScreenRow'/>ŘĀ                  21
        <see cref='Hantek2xx2.Series'/>ăā
        <see cref='Hantek2xx2.Slope'/>ǶĀ
        <see cref='Hantek2xx2.Spectrum'/>ŋĀ                   8
        <see cref='Hantek2xx2.State'/>œĀ                      16
        <see cref='Hantek2xx2.Subscription'/>ŐĀ               13
        <see cref='Hantek2xx2.Sweep'/>ǷĀ
        <see cref='Hantek2xx2.TimeDiv'/>ǴĀ
        <see cref='Hantek2xx2.Trigger'/>ŊĀ                    7
        <see cref='Hantek2xx2.Vertical'/>ňĀ                   0
        <see cref='Hantek2xx2.View'/>ǵĀ
        <see cref='Hantek2xx2.Wave'/>ǽĀ
        <see cref='Hantek2xx2.WaveTable'/>ōĀ                  10
        <see cref='Hantek2xx2.Window'/>ǹĀ
        <see cref='Hantek2xx2.ZeroCalibrate'/>ŜĀ              25
        <see cref='Hantek2xx2.ZeroClear'/>ŝĀ                  26
        <see cref='Hantek2xx2.ZeroInterleave'/>ŕĀ             19
        <see cref='Health'/>ă                                 2
        <see cref='Horizontal'/>Ą                             3
        <see cref='ImageCheck'/>ıĀ
        <see cref='ImageCrc'/>ťĀ
        <see cref='ImagePosition'/>Š
        <see cref='Inputs'/>ŰĀ
        <see cref='Lines'/>Č
        <see cref='LinesData'/>đ                              12
        <see cref='ListCaptures'/>ľ                           10
        <see cref='LogicCode'/>ŧĀ
        <see cref='LogicSetup'/>Ĉ                             7
        <see cref='LogPoints'/>Ė                              17
        <see cref='Lost'/>Ē                                   13
        <see cref='LostSamples'/>Ĭ                            0
        <see cref='Measurements'/>ē                           14
        <see cref='Meter'/>ĉ                                  8
        <see cref='MeterFunction'/>ĥ
        <see cref='MeterReading'/>Ĕ                           15
        <see cref='MeterSubscription'/>Ł                      0
        <see cref='Note'/>Ę                                   19
        <see cref='Passport'/>Ă                               1
        <see cref='PowerOff'/>ļ                               8
        <see cref='Press'/>űĀ
        <see cref='Probe'/>ŭĀ
        <see cref='Problem'/>ĝ                                20
        <see cref='ReadCapture'/>Ŀ                            11
        <see cref='ReadScreen'/>ĳ                             4
        <see cref='ResetSettings'/>ĵ                          5
        <see cref='ResetStatistics'/>Ĳ                        3
        <see cref='Restart'/>į                                3
        <see cref='SampleFormat'/>Ĩ
        <see cref='SampleIndex'/>šĀ
        <see cref='SamplesPosition'/>Ş
        <see cref='SaveCapture'/>Ĵ                            2
        <see cref='SaveSettings'/>Ļ                           7
        <see cref='Signature'/>ÿ                              0
        <see cref='Slope'/>ģ
        <see cref='Slot'/>Ċ
        <see cref='SlotKind'/>ĩ
        <see cref='Smoothing'/>ğ
        <see cref='STM32F103.Calibration'/>Ň                  9
        <see cref='STM32F103.Frame'/>ŉ                        11
        <see cref='STM32F103.Generator'/>Ņ                    7
        <see cref='STM32F103.Horizontal'/>ł                   4
        <see cref='STM32F103.Info'/>ň                         10
        <see cref='STM32F103.Logic'/>Ō                        14
        <see cref='STM32F103.Mode'/>ųĀ
        <see cref='STM32F103.Problem'/>ō                      15
        <see cref='STM32F103.Problem.Code'/>ŵĀ
        <see cref='STM32F103.Samples'/>ŋ                      13
        <see cref='STM32F103.StreamScale'/>Ŋ                  12
        <see cref='STM32F103.Subscription'/>ņ                 8
        <see cref='STM32F103.Trigger'/>ń                      6
        <see cref='STM32F103.TriggerSource'/>ŴĀ
        <see cref='STM32F103.Vertical'/>Ń                     5
        <see cref='STM32G474.Bootloader'/>ŝ                   20
        <see cref='STM32G474.Calibration'/>Ŗ                  12
        <see cref='STM32G474.Frame'/>Ř                        14
        <see cref='STM32G474.Gain'/>ŸĀ
        <see cref='STM32G474.Horizontal'/>Ŏ                   4
        <see cref='STM32G474.Info'/>ŗ                         13
        <see cref='STM32G474.Input'/>ŶĀ
        <see cref='STM32G474.Logic'/>ś                        18
        <see cref='STM32G474.Overclock'/>ŷĀ
        <see cref='STM32G474.Problem'/>Ŝ                      19
        <see cref='STM32G474.Problem.Code'/>ŻĀ
        <see cref='STM32G474.Samples'/>Ś                      16
        <see cref='STM32G474.Shape'/>ŹĀ
        <see cref='STM32G474.Square'/>Œ                       8
        <see cref='STM32G474.StreamBits'/>źĀ
        <see cref='STM32G474.StreamScale'/>ř                  15
        <see cref='STM32G474.Subscription'/>ŕ                 11
        <see cref='STM32G474.Trigger'/>ő                      7
        <see cref='STM32G474.Vertical'/>Ő                     6
        <see cref='STM32G474.Wave'/>œ                         9
        <see cref='STM32G474.WaveTable'/>Ŕ                    10
        <see cref='STM32G474.Wiring'/>ŏ                       5
        <see cref='Stop'/>İ                                   0
        <see cref='StreamData'/>Đ                             11
        <see cref='StreamPosition'/>ď
        <see cref='StreamStart'/>Ď                            10
        <see cref='Subscription'/>Ě
        <see cref='TimeMark'/>ė                               18
        <see cref='Trace'/>ŲĀ
        <see cref='Trigger'/>Ć                                5
        <see cref='TriggerMode'/>ġ
        <see cref='TriggerType'/>Ģ
        <see cref='TwoChannels'/>ŨĀ
        <see cref='Unit'/>Ħ
        <see cref='VDS3102.Acquisition'/>Ĥā                   18
        <see cref='VDS3102.AdcClock'/>ōā
        <see cref='VDS3102.AddressOrigin'/>Ÿā
        <see cref='VDS3102.Averages'/>ńā
        <see cref='VDS3102.BenchCalibration'/>Ļā              42
        <see cref='VDS3102.BenchCalibration.Step'/>ŏā
        <see cref='VDS3102.BenchRequest'/>ļā                  43
        <see cref='VDS3102.BenchRequest.Item'/>Őā
        <see cref='VDS3102.BoardIdentity'/>ĵā                 36
        <see cref='VDS3102.CalibrationScript'/>ĺā             41
        <see cref='VDS3102.CalibrationTables'/>ĸā             39
        <see cref='VDS3102.ClearKeys'/>Ůā                     49
        <see cref='VDS3102.Client'/>ƌā
        <see cref='VDS3102.Clients'/>ƍā                       66
        <see cref='VDS3102.CoarseGain'/>Ĳā                    33
        <see cref='VDS3102.Depth'/>Ńā
        <see cref='VDS3102.DropoutTrigger'/>żā                54
        <see cref='VDS3102.EdgeTrigger'/>ĝā                   8
        <see cref='VDS3102.FineGain'/>ıā                      32
        <see cref='VDS3102.FlashData'/>Ŀā                     46
        <see cref='VDS3102.FlashTarget'/>Źā
        <see cref='VDS3102.FullScale'/>İā                     31
        <see cref='VDS3102.FullScale.Table'/>Ŏā
        <see cref='VDS3102.GatewayAt'/>Ɛā                     67
        <see cref='VDS3102.Generator'/>ƈā                     63
        <see cref='VDS3102.HighResolution'/>Žā                55
        <see cref='VDS3102.History'/>ƃā                       58
        <see cref='VDS3102.HistoryEntry'/>ƅā                  60
        <see cref='VDS3102.Horizontal'/>ěā                    4
        <see cref='VDS3102.Info'/>ħā                          22
        <see cref='VDS3102.LanSecurity'/>ųā
        <see cref='VDS3102.LevelToMiddle'/>ĥā                 19
        <see cref='VDS3102.LinkKind'/>Ǝā
        <see cref='VDS3102.Mask'/>Ɔā                          61
        <see cref='VDS3102.MaskTest'/>Ƈā                      62
        <see cref='VDS3102.MemoryData'/>Īā                    25
        <see cref='VDS3102.MemoryStart'/>ĩā                   24
        <see cref='VDS3102.Network'/>ģā                       15
        <see cref='VDS3102.NextAdcPhase'/>Ĵā                  35
        <see cref='VDS3102.OffsetDac'/>Įā                     29
        <see cref='VDS3102.Outputs'/>Ģā                       14
        <see cref='VDS3102.PairCommit'/>Ƌā                    65
        <see cref='VDS3102.PairKeys'/>ŭā                      48
        <see cref='VDS3102.PairOffer'/>Ɗā                     64
        <see cref='VDS3102.PulseTrigger'/>Ğā                  10
        <see cref='VDS3102.Range'/>łā
        <see cref='VDS3102.ReadCalibration'/>ķā               38
        <see cref='VDS3102.ReadCalibrationScript'/>Ĺā         40
        <see cref='VDS3102.ReadFlash'/>ľā                     45
        <see cref='VDS3102.ReadHistory'/>Ƅā                   59
        <see cref='VDS3102.ReadMemory'/>Ĩā                    23
        <see cref='VDS3102.RestoreFactoryCalibration'/>ĭā     28
        <see cref='VDS3102.RuntTrigger'/>źā                   52
        <see cref='VDS3102.Security'/>Ŭā                      47
        <see cref='VDS3102.SelfCalibrate'/>īā                 26
        <see cref='VDS3102.SelfCalibrationProgress'/>Ĭā       27
        <see cref='VDS3102.SlopeTrigger'/>ğā                  11
        <see cref='VDS3102.Spectrum'/>ġā                      13
        <see cref='VDS3102.SpectrumSource'/>ŋā
        <see cref='VDS3102.StoreCalibration'/>Ķā              37
        <see cref='VDS3102.Subscription'/>Ħā                  21
        <see cref='VDS3102.SyncOutput'/>Ōā
        <see cref='VDS3102.TimeCondition'/>Ňā
        <see cref='VDS3102.Trigger'/>Ĝā                       5
        <see cref='VDS3102.TriggerKind'/>ņā
        <see cref='VDS3102.TriggerShift'/>įā                  30
        <see cref='VDS3102.TriggerSource'/>Ņā
        <see cref='VDS3102.TriggerState'/>Ŋā
        <see cref='VDS3102.TriggerValue'/>ĳā                  34
        <see cref='VDS3102.UpdateBegin'/>Ľā                   44
        <see cref='VDS3102.UpdateData'/>Ŷā                    50
        <see cref='VDS3102.UpdateWrite'/>ŷā                   51
        <see cref='VDS3102.Vertical'/>Ěā                      0
        <see cref='VDS3102.VideoStandard'/>ňā
        <see cref='VDS3102.VideoSync'/>ŉā
        <see cref='VDS3102.VideoTrigger'/>Ġā                  12
        <see cref='VDS3102.WindowTrigger'/>Żā                 53
        <see cref='VDS3102.Zoom'/>Ƃā                          57
        <see cref='VDS3102.ZoomSpan'/>ƀā
        <see cref='VDS3102.ZoomSpans'/>Ɓā                     56
        <see cref='VDS3102Link.Answered'/>ŀā
        <see cref='Viewer.AnalysisOption'/>śā
        <see cref='Viewer.DateForm'/>ůā
        <see cref='Viewer.HourForm'/>Űā
        <see cref='Viewer.Instruments'/>čā
        <see cref='Viewer.Instruments.DSO150'/>ĕā
        <see cref='Viewer.Instruments.DSO5012H'/>Ēā
        <see cref='Viewer.Instruments.DSO510'/>ēā
        <see cref='Viewer.Instruments.DSOTC3'/>Ĕā
        <see cref='Viewer.Instruments.FNIRSI1013D'/>Ėā
        <see cref='Viewer.Instruments.FNIRSI2C23T'/>ėā
        <see cref='Viewer.Instruments.FNIRSI2C53T'/>Ęā
        <see cref='Viewer.Instruments.Hantek2xx2'/>ęā
        <see cref='Viewer.Instruments.STM32F103'/>Ďā
        <see cref='Viewer.Instruments.STM32G431'/>Đā
        <see cref='Viewer.Instruments.STM32G474'/>ďā
        <see cref='Viewer.Instruments.VDS3102'/>Łā
        <see cref='Viewer.Instruments.ZT703S'/>đā
        <see cref='Viewer.KeptAnalysis'/>Ŝā                   10
        <see cref='Viewer.KeptBeams'/>Əā                      26
        <see cref='Viewer.KeptBode'/>ťā                       17
        <see cref='Viewer.KeptBodeReference'/>Ŧā              18
        <see cref='Viewer.KeptChannel'/>Ŗā
        <see cref='Viewer.KeptDecoder'/>ţā                    15
        <see cref='Viewer.KeptGateways'/>Ŕā                   4
        <see cref='Viewer.KeptInstrument'/>ŕā                 5
        <see cref='Viewer.KeptItem'/>őā                       1
        <see cref='Viewer.KeptLanKey'/>ũā                     21
        <see cref='Viewer.KeptLive'/>Śā                       9
        <see cref='Viewer.KeptMask'/>Ɖā                       25
        <see cref='Viewer.KeptMath'/>Şā                       12
        <see cref='Viewer.KeptPage'/>œā                       3
        <see cref='Viewer.KeptPanel'/>ŗā                      6
        <see cref='Viewer.KeptRecord'/>ūā                     23
        <see cref='Viewer.KeptRecorders'/>ŧā                  19
        <see cref='Viewer.KeptReference'/>Ūā                  22
        <see cref='Viewer.KeptSealed'/>Œā                     2
        <see cref='Viewer.KeptSequence'/>Ũā                   20
        <see cref='Viewer.KeptSources'/>ŝā                    11
        <see cref='Viewer.KeptView'/>šā                       14
        <see cref='Viewer.KeptVoltmeter'/>Řā                  7
        <see cref='Viewer.KeptWatchdog'/>řā                   8
        <see cref='Viewer.KeptWave'/>Ťā                       16
        <see cref='Viewer.KeptXY'/>Šā                         13
        <see cref='Viewer.KeptZoom'/>ſā                       24
        <see cref='Viewer.ListRecordings'/>ĉā                 23
        <see cref='Viewer.LiveData'/>űā
        <see cref='Viewer.Record'/>ŇĀ                         21
        <see cref='Viewer.Recording'/>Ċā                      24
        <see cref='Viewer.Recordings'/>Čā                     25
        <see cref='Viewer.Shown'/>Ųā
        <see cref='Viewer.StopRecording'/>Ĉā                  22
        <see cref='Viewer.Stored'/>ċā
        <see cref='Viewer.WireChoice'/>Ţā
        <see cref='Viewer.XyAxis'/>şā
        <see cref='Viewer.ZoomWindow'/>žā
        <see cref='VoltsDiv'/>ŮĀ
        <see cref='Waveform'/>Ĥ
        <see cref='ZT703S.ArbitraryTable'/>Ƭ                  33
        <see cref='ZT703S.AutoSetup'/>ƪ                       31
        <see cref='ZT703S.BacklightOff'/>ƗĀ
        <see cref='ZT703S.CancelZero'/>Ʈ                      35
        <see cref='ZT703S.Capture'/>Ů                         18
        <see cref='ZT703S.CaptureData'/>ŷ                     26
        <see cref='ZT703S.CaptureEntry'/>ŵ
        <see cref='ZT703S.Captures'/>Ŷ                        25
        <see cref='ZT703S.Channel'/>Ţ                         6
        <see cref='ZT703S.ChannelId'/>ſĀ
        <see cref='ZT703S.ChannelScale'/>ŭ
        <see cref='ZT703S.Command'/>ƕĀ
        <see cref='ZT703S.CounterQuality'/>ƓĀ
        <see cref='ZT703S.CounterReading'/>ű                  21
        <see cref='ZT703S.Crash'/>Ź                           28
        <see cref='ZT703S.Crash.Cause'/>ƞĀ
        <see cref='ZT703S.Crash.Image'/>ƟĀ
        <see cref='ZT703S.DeleteCapture'/>Ʊ                   38
        <see cref='ZT703S.Generator'/>ũ                       13
        <see cref='ZT703S.Health'/>Ŭ                          16
        <see cref='ZT703S.Horizontal'/>ţ                      7
        <see cref='ZT703S.IdleLevel'/>ƘĀ
        <see cref='ZT703S.Info'/>Ū                            14
        <see cref='ZT703S.InstrumentMode'/>žĀ
        <see cref='ZT703S.JunctionSource'/>ƌĀ
        <see cref='ZT703S.Key'/>ƔĀ
        <see cref='ZT703S.ListCaptures'/>Ư                    36
        <see cref='ZT703S.Logic'/>Ŧ                           10
        <see cref='ZT703S.Mcu'/>ŽĀ
        <see cref='ZT703S.MeterFunction'/>ƇĀ
        <see cref='ZT703S.MeterReading'/>Ű                    20
        <see cref='ZT703S.MeterSettings'/>Ũ                   12
        <see cref='ZT703S.Mode'/>ť                            9
        <see cref='ZT703S.Model'/>żĀ
        <see cref='ZT703S.Outcome'/>ƖĀ
        <see cref='ZT703S.Output'/>Ų                          22
        <see cref='ZT703S.OutputFault'/>ƒĀ
        <see cref='ZT703S.OutputLevel'/>ƎĀ
        <see cref='ZT703S.Panel'/>ŧ                           11
        <see cref='ZT703S.PowerOff'/>ƙĀ
        <see cref='ZT703S.PressKey'/>ƫ                        32
        <see cref='ZT703S.Quantity'/>ƈĀ
        <see cref='ZT703S.RangeMode'/>ƊĀ
        <see cref='ZT703S.ReadCapture'/>ư                     37
        <see cref='ZT703S.RecordLength'/>ƂĀ
        <see cref='ZT703S.Result'/>Ÿ                          27
        <see cref='ZT703S.Run'/>ƨ                             29
        <see cref='ZT703S.Samples'/>ů                         19
        <see cref='ZT703S.SavedGain'/>ơ                       4
        <see cref='ZT703S.SavedGuard'/>Ƨ                      8
        <see cref='ZT703S.SavedInterleave'/>ƣ                 6
        <see cref='ZT703S.SavedInterleave.Clock'/>Ƥ
        <see cref='ZT703S.SavedMatch'/>ƥ                      7
        <see cref='ZT703S.SavedMatch.Front'/>Ʀ
        <see cref='ZT703S.SavedPwm'/>Ƣ                        5
        <see cref='ZT703S.SavedQc'/>Ɣ                         1
        <see cref='ZT703S.SavedQc.Check'/>ƕ
        <see cref='ZT703S.SavedSettings'/>ź                   0
        <see cref='ZT703S.SavedSettings.Bode'/>Ƃ
        <see cref='ZT703S.SavedSettings.Can'/>Ƌ
        <see cref='ZT703S.SavedSettings.Capture'/>ƀ
        <see cref='ZT703S.SavedSettings.Codes'/>Ƅ
        <see cref='ZT703S.SavedSettings.Decode'/>Ɔ
        <see cref='ZT703S.SavedSettings.Display'/>Ż
        <see cref='ZT703S.SavedSettings.Hold'/>Ɛ
        <see cref='ZT703S.SavedSettings.Holding'/>Ƒ
        <see cref='ZT703S.SavedSettings.Keys'/>Ɓ
        <see cref='ZT703S.SavedSettings.Levels'/>Ƈ
        <see cref='ZT703S.SavedSettings.Lines'/>ƌ
        <see cref='ZT703S.SavedSettings.LogWarn'/>Ə
        <see cref='ZT703S.SavedSettings.Loop'/>Ɠ
        <see cref='ZT703S.SavedSettings.Meter'/>Ǝ
        <see cref='ZT703S.SavedSettings.Noise'/>ƈ
        <see cref='ZT703S.SavedSettings.Output'/>ƃ
        <see cref='ZT703S.SavedSettings.Power'/>ż
        <see cref='ZT703S.SavedSettings.Probe'/>Ž
        <see cref='ZT703S.SavedSettings.Program'/>ƅ
        <see cref='ZT703S.SavedSettings.Spi'/>Ɗ
        <see cref='ZT703S.SavedSettings.Temperature'/>ƒ
        <see cref='ZT703S.SavedSettings.Times'/>ž
        <see cref='ZT703S.SavedSettings.Trigger'/>ſ
        <see cref='ZT703S.SavedSettings.Uart'/>Ɖ
        <see cref='ZT703S.SavedSettings.Wires'/>ƍ
        <see cref='ZT703S.SavedSettingsMore'/>Ŵā              9
        <see cref='ZT703S.SavedTheme'/>Ɩ                      2
        <see cref='ZT703S.SavedTheme.Counter'/>ƞ
        <see cref='ZT703S.SavedTheme.Cursors'/>Ɲ
        <see cref='ZT703S.SavedTheme.Element'/>Ɨ
        <see cref='ZT703S.SavedTheme.Extra'/>ƚ
        <see cref='ZT703S.SavedTheme.Look'/>Ɯ
        <see cref='ZT703S.SavedTheme.MathTrace'/>Ɵ
        <see cref='ZT703S.SavedTheme.Trace'/>ƛ
        <see cref='ZT703S.SavedTheme.View'/>Ƙ
        <see cref='ZT703S.SavedTheme.Zoom'/>ƙ
        <see cref='ZT703S.SavedThemeMore'/>ŵā                 10
        <see cref='ZT703S.SavedZero'/>Ơ                       3
        <see cref='ZT703S.ScreenImage'/>ų                     23
        <see cref='ZT703S.Shape'/>ƍĀ
        <see cref='ZT703S.Single'/>Ʃ                          30
        <see cref='ZT703S.SquareDrive'/>ƏĀ
        <see cref='ZT703S.State'/>ū                           15
        <see cref='ZT703S.Status'/>ƉĀ
        <see cref='ZT703S.Subscription'/>š                    5
        <see cref='ZT703S.SweepDirection'/>ƑĀ
        <see cref='ZT703S.SweepMode'/>ƐĀ
        <see cref='ZT703S.Thermocouple'/>ƋĀ
        <see cref='ZT703S.TimeDiv'/>ƁĀ
        <see cref='ZT703S.Track'/>ƝĀ
        <see cref='ZT703S.Trigger'/>Ť                         8
        <see cref='ZT703S.TriggerCondition'/>ƄĀ
        <see cref='ZT703S.TriggerType'/>ƃĀ
        <see cref='ZT703S.VideoEvent'/>ƆĀ
        <see cref='ZT703S.VideoStandard'/>ƅĀ
        <see cref='ZT703S.VoltsDiv'/>ƀĀ
        <see cref='ZT703S.Wake'/>ƚĀ
        <see cref='ZT703S.Zero'/>ƛĀ
        <see cref='ZT703S.Zeroing'/>Ŵ                         24
        <see cref='ZT703S.ZeroResult'/>ƜĀ
        <see cref='ZT703S.ZeroScope'/>ƭ                       34
    */
    /** project
        <see cref='AdHocScope'/>ǪčǳĪď

        hosts
        <see cref='STM32F103'/>ÿ 0
        <see cref='Viewer'/>Ā
        <see cref='STM32G474'/>ā 1
        <see cref='STM32G431'/>Ă 2
        <see cref='ZT703S'/>ă 3
        <see cref='DSO5012H'/>Ą 4
        <see cref='DSO510'/>ą 5
        <see cref='DSOTC3'/>Ć 6
        <see cref='DSO150'/>ć 7
        <see cref='FNIRSI1013D'/>Ĉ 8
        <see cref='FNIRSI2C23T'/>ĉ 9
        <see cref='FNIRSI2C53T'/>Ċ 10
        <see cref='Hantek2xx2'/>ċ 11
        <see cref='VDS3102'/>Č 12
        <see cref='Store'/>č
        <see cref='STM32G431Peers'/>Ď
        <see cref='VDS3102Peers'/>ď
        <see cref='STM32F103Peers'/>Đ
        <see cref='STM32G474Peers'/>đ
        <see cref='ZT703SPeers'/>Ē
        <see cref='DSO5012HPeers'/>ē
        <see cref='DSO510Peers'/>Ĕ
        <see cref='DSOTC3Peers'/>ĕ
        <see cref='DSO150Peers'/>Ė
        <see cref='FNIRSI1013DPeers'/>ė
        <see cref='FNIRSI2C23TPeers'/>Ę
        <see cref='FNIRSI2C53TPeers'/>ę
        <see cref='Hantek2xx2Peers'/>Ě

        connections
        <see cref='STM32F103Link'/>ÿ
        <see cref='DataFile'/>Ā
        <see cref='STM32G474Link'/>ā
        <see cref='STM32G431Link'/>Ă
        <see cref='ZT703SLink'/>ă
        <see cref='DSO5012HLink'/>Ą
        <see cref='DSO510Link'/>ą
        <see cref='DSOTC3Link'/>Ć
        <see cref='DSO150Link'/>ć
        <see cref='FNIRSI1013DLink'/>Ĉ
        <see cref='FNIRSI2C23TLink'/>ĉ
        <see cref='FNIRSI2C53TLink'/>Ċ
        <see cref='Hantek2xx2Link'/>ċ
        <see cref='ZT703SStoredFile'/>Č
        <see cref='DSO510SettingsFile'/>č
        <see cref='VDS3102Link'/>Ď
        <see cref='SettingsFile'/>ď
        <see cref='STM32G431Requests'/>Đ
        <see cref='VDS3102Requests'/>đ
        <see cref='STM32F103Requests'/>Ē
        <see cref='STM32G474Requests'/>ē
        <see cref='ZT703SRequests'/>Ĕ
        <see cref='DSO5012HRequests'/>ĕ
        <see cref='DSO510Requests'/>Ė
        <see cref='DSOTC3Requests'/>ė
        <see cref='DSO150Requests'/>Ę
        <see cref='FNIRSI1013DRequests'/>ę
        <see cref='FNIRSI2C23TRequests'/>Ě
        <see cref='FNIRSI2C53TRequests'/>ě
        <see cref='Hantek2xx2Requests'/>Ĝ

        states
        <see cref='DataFile.Start'/>ÿ
        <see cref='DSO150Link.Start'/>ÿ
        <see cref='DSO150Requests.Start'/>ÿ
        <see cref='DSO5012HLink.Start'/>ÿ
        <see cref='DSO5012HRequests.Start'/>ÿ
        <see cref='DSO510Link.Start'/>ÿ
        <see cref='DSO510Requests.Start'/>ÿ
        <see cref='DSO510SettingsFile.Start'/>ÿ
        <see cref='DSOTC3Link.Start'/>ÿ
        <see cref='DSOTC3Requests.Start'/>ÿ
        <see cref='FNIRSI1013DLink.Start'/>ÿ
        <see cref='FNIRSI1013DRequests.Start'/>ÿ
        <see cref='FNIRSI2C23TLink.Start'/>ÿ
        <see cref='FNIRSI2C23TRequests.Start'/>ÿ
        <see cref='FNIRSI2C53TLink.Start'/>ÿ
        <see cref='FNIRSI2C53TRequests.Start'/>ÿ
        <see cref='Hantek2xx2Link.Start'/>ÿ
        <see cref='Hantek2xx2Requests.Start'/>ÿ
        <see cref='SettingsFile.Start'/>ÿ
        <see cref='STM32F103Link.Start'/>ÿ
        <see cref='STM32F103Requests.Start'/>ÿ
        <see cref='STM32G431Link.Start'/>ÿ
        <see cref='STM32G431Requests.Start'/>ÿ
        <see cref='STM32G474Link.Start'/>ÿ
        <see cref='STM32G474Requests.Start'/>ÿ
        <see cref='VDS3102Link.Start'/>ÿ
        <see cref='VDS3102Requests.Start'/>ÿ
        <see cref='ZT703SLink.Start'/>ÿ
        <see cref='ZT703SRequests.Start'/>ÿ
        <see cref='ZT703SStoredFile.Start'/>ÿ
    */
    /**
        One protocol for every instrument of AdHocScope, and one data file.

        An instrument says what it can ( Passport ), the viewer builds its controls from that and shows what the data
        packs carry. A data file is the same packs one after another: it starts with Signature and Passport, so a
        viewer opens it as if it had reached the instrument it came from.

        Three rules make one format fit instruments that have little in common:
        .   what an instrument has not, it does not list in its Passport and does not send; the format holds it all;
        .   choices ( ranges, time bases, probes ) are listed in the Passport as physical values, a setting names one by
        .   its place in the list;
        .   samples travel as the instrument has them, and every block says itself what they mean: whose they are, the
        .   volts of a code and the code of 0 V, the time of the first one and between two. A reader needs no constants
        .   of any instrument, and an instrument neither reorders its memory nor computes in floating point.

        Volts at the probe tip of a sample `raw` of a Slot:
        .   code  = raw / divisor + ( sixteenths ? sixteenths / 16 : 0 )
        .   volts = ( code - zero_q8 / 256 ) * nv_per_code / 1e9 * probe_tenths / 10
    */
    public interface AdHocScope
    {
        /// The version of this protocol and of its data file. It goes up with every change of this description:
        /// common/protocol/format.mjs tells when it was forgotten.
        const int FORMAT = 1;

        /// The first field of Signature: the bytes are of AdHocScope.
        const uint MAGIC = 0x43534841; // "AHSC"

        const int MAX_NAME = 40;
        const int MAX_TEXT = 200;
        const int MAX_CHANNELS = 32;
        const int MAX_LINES = 32;
        const int MAX_CHOICES = 48;          // of one list of the Passport
        const int MAX_GENERATORS = 4;
        const int MAX_SLOTS = 40;            // of one repeating group of samples
        const int MAX_BLOCKS = 32;           // of one Capture
        const int MAX_BLOCK_BYTES = 1 << 17; // a longer record takes several blocks
        const int MAX_STREAM_BYTES = 4096;
        const int MAX_TABLE = 4096;          // bytes of a custom waveform
        const int MAX_POINTS = 1024;         // of one LogPoints

        // ------------------------------------------------------------------------------------------- what exists

        enum Coupling { DC, AC, GND, }

        enum Smoothing { Off, Low, Medium, High, }

        enum Acquire { Sample, Average, Peak, EquivalentTime, }

        enum TriggerMode { Auto, Normal, Single, Free, }

        enum TriggerType { Edge, PulseLonger, PulseShorter, PulseInside, PulseOutside, NthEdge, Timeout, Runt, Transition, Video, }

        enum Slope { Rising, Falling, Either, }

        enum Waveform
        {
            Sine, Square, Pulse, Triangle, Sawtooth, DC, Noise, HalfSine, PositiveSine, FullWaveSine, ExpRise, ExpFall,
            Custom, // the shape of Generator.table
        }

        enum MeterFunction
        {
            Auto, VoltsDC, VoltsAC, MilliVoltsDC, MilliVoltsAC, AmperesDC, AmperesAC, MilliAmperesDC, MilliAmperesAC,
            Resistance, Continuity, Diode, Capacitance, TemperatureC, TemperatureF, LiveWire, Loop4to20mA,
        }

        enum Unit { None, Volt, Ampere, Ohm, Farad, Celsius, Fahrenheit, Hertz, Second, Percent, }

        /// What an instrument does besides what its lists tell.
        [Flags]
        enum Features : uint
        {
            Stream, LinesFromAnalog, ForceTrigger, AutoSet, AutoZero, SaveSettings, ResetSettings, PowerOff, Beep,
            Battery, Drive, FirmwareUpdate, Pairing, ScreenImage, Counter,
        }

        /// How the numbers of a block are laid in its bytes, the low byte first.
        enum SampleFormat
        {
            U8, S8, U16, S16, U32,
            U12, // two in three bytes: the first takes the first byte and the low half of the second
        }

        enum SlotKind
        {
            Value,
            Min,   // the lowest of the stretch of a peak detector
            Max,   // the highest of it
        }

        // ---------------------------------------------------------------------------------------------- identity

        /**
            The first pack of a data file and the first answer of an instrument. Its fields never change, so a reader of
            any version can say of any file what it is and which viewer opens it.
        */
        class Signature
        {
            uint                    magic;      // MAGIC
            ushort                  format;     // FORMAT of the writer
            [D(+MAX_NAME)] string   instrument; // "FNIRSI DSO-510"
            [D(+MAX_TEXT)] string   viewer;     // the viewer made for it: a name and an address
            [D(+MAX_NAME)] string   firmware;
        }

        /// One analog input.
        class ChannelSpec
        {
            [D(+MAX_NAME)] string        name;
            [D(MAX_CHOICES)] uint[,,]    uv_per_div;   // ranges at the probe x1, microvolts; 0 - the input grounded
            [D(MAX_CHOICES), MinMax(0, 1_000_000)] uint[,,] probe_tenths; // x1 is 10
            [D(3)] Coupling[,,]          couplings;
            bool                         probe_in_instrument;  // false: the viewer multiplies, the instrument needs not know
            bool                         coupling_read_only;   // a mechanical switch
            short?                       offset_min;   // of 0 V from the middle of the screen, codes; absent: fixed
            short?                       offset_max;
        }

        class GeneratorSpec
        {
            [D(+MAX_NAME)] string  name;
            [D(16)] Waveform[,,]   waveforms;
            MilliHertz             min_mhz;          // millihertz
            MilliHertz             max_mhz;
            ushort                 min_amplitude_mv; // peak to peak; both equal: fixed
            ushort                 max_amplitude_mv;
            ushort                 max_offset_mv;    // either way; 0 - none
            ushort                 min_duty_permille;
            ushort                 max_duty_permille;
            ushort                 table_points;     // of a Custom waveform
            [MinMax(0, 16)] byte   table_bits;
        }

        /**
            What the instrument can. The viewer builds its controls from it and from nothing else.
        */
        class Passport
        {
            [D(+MAX_NAME)] string                  serial;
            Features                               features;
            [D(MAX_CHANNELS)] ChannelSpec[,,]      channels;
            [D(MAX_LINES, +12)] string[,,]         lines;          // names of the logic lines
            [D(MAX_CHOICES)] ulongJS[,,]           ps_per_div;     // time bases, picoseconds
            [MinMax(0, 31)] byte                   divisions_x;
            [MinMax(0, 31)] byte                   divisions_y;
            [D(16)] uint[,,]                       record_lengths; // samples of one input the viewer may ask
            [MinMax(0, 1_000_000_000_000)] ulong   max_rate_hz;
            uint                                   max_stream_hz;  // 0 - no stream
            [D(10)] TriggerType[,,]                trigger_types;
            [D(4)] TriggerMode[,,]                 trigger_modes;
            [D(3)] Slope[,,]                       slopes;
            uint                                   trigger_channels; // bit n: the channel n may trigger
            uint                                   trigger_lines;
            [D(MAX_GENERATORS)] GeneratorSpec[,,]  generators;
            [D(17)] MeterFunction[,,]              meter_functions;
            [D(32, +16)] string[,,]                keys;           // of the front panel
        }

        class Health
        {
            ushort?                   battery_mv;
            [MinMax(0, 100)] byte?    battery_percent;
            bool?                     charging;
            [Decimal(4, 1)] decimal?  temperature_c;
        }

        // ----------------------------------------------------------------------------------------------- settings
        // Send only the fields to change; the instrument answers with the whole group as it is after its own limits.

        class Horizontal
        {
            [MinMax(0, MAX_CHOICES - 1)] byte? time_div;          // place in Passport.ps_per_div
            uint?                        record_length;
            [MinMax(0, 1000)] ushort?    trigger_permille;  // of the trigger in the record, from its start
            Acquire?                     acquire;
            uint?                        stream_hz;         // 0 - no stream
            bool?                        running;
        }

        class Channel
        {
            [MinMax(0, 31)] byte   channel;
            bool?                  on;
            [MinMax(0, MAX_CHOICES - 1)] byte? range_index; // place in uv_per_div
            [MinMax(0, MAX_CHOICES - 1)] byte? probe;    // place in probe_tenths
            Coupling?              coupling;
            short?                 offset;   // codes
            Smoothing?             smoothing;
            bool?                  invert;
        }

        class Trigger
        {
            TriggerMode?  mode;
            TriggerType?  kind;
            Slope?        slope;
            byte?         source;        // a channel; 128 + n - the logic line n
            int?          level_q8;      // codes of the source, in 1/256
            int?          level2_q8;     // of a window or a runt
            uint?         hysteresis_q8;
            Nanoseconds?  min_ns;        // of a pulse, a timeout
            Nanoseconds?  max_ns;
            Nanoseconds?  holdoff_ns;
            [MinMax(0, 16_777_215)] uint? count;         // of NthEdge
        }

        class Generator
        {
            [MinMax(0, 3)] byte        output;
            bool?                      on;
            Waveform?                  waveform;
            MilliHertz?                frequency_mhz;
            MilliHertz?                actual_mhz;   // what the hardware really makes; told by the instrument
            ushort?                    amplitude_mv; // peak to peak
            short?                     offset_mv;
            [MinMax(0, 1000)] ushort?  duty_permille;
            [D(MAX_TABLE)] Binary[]?   table;        // one period, numbers of table_bits, the low byte first
        }

        /// The logic lines. Made of the analog inputs when the Passport says LinesFromAnalog.
        class LogicSetup
        {
            uint?  lines;        // bit n: the line n is recorded
            short? threshold_mv;
        }

        class Meter
        {
            bool?          on;
            MeterFunction? measures;
            [MinMax(0, 31)] byte? range_index; // 0 - chosen by the instrument
            bool?          hold;
            bool?          relative;
        }

        // --------------------------------------------------------------------------------------------------- data

        /// One place of the repeating group of numbers of a block: whose they are and what they mean.
        class Slot
        {
            [MinMax(0, 31)] byte  channel;
            SlotKind              kind;
            uint                  nv_per_code;  // nanovolts at the input; 0 - not calibrated, codes only
            int                   zero_q8;      // the code of 0 V, in 1/256
            [MinMax(0, 1_000_000)] uint probe_tenths; // the probe the samples were taken with
            int                   delay;        // ticks from the start of a group to this number
        }

        /**
            Samples as the instrument has them: a group of `slots`, then the next one, `period` ticks later. Channels
            taken in turn, interleaved converters, the lowest and the highest of a peak detector are all slots.
        */
        class Block
        {
            uint                              tick_hz;
            uint                              period;   // ticks from a group to the next
            longJS                            start;    // ticks from the trigger to the first group
            [D(MAX_SLOTS)] Slot[,,]           slots;
            SampleFormat                      format;
            [MinMax(1, 65_536)] uint          divisor;  // code = number / divisor: sums and fractions of codes
            [D(MAX_BLOCK_BYTES)] Binary[,,]   codes;
            [D(MAX_BLOCK_BYTES), MinMax(-8, 7)] sbyte[,,]? sixteenths; // one for each number, added to its code
        }

        /// Logic lines: a sample is `width` bits, the low one first, a bit for each line set in `lines`, in their order.
        class Lines
        {
            uint                              tick_hz;
            uint                              period;
            longJS                            start;
            uint                              lines;
            [MinMax(1, 32)] byte              width;   // 1, 2, 4, 8, 16 or 32
            uint                              samples;
            [D(MAX_BLOCK_BYTES)] Binary[,,]   bits;
        }

        /// One record of the instrument: all its inputs and lines around one trigger.
        class Capture
        {
            uint                        record;
            bool                        triggered; // false: shown without a trigger
            [D(MAX_BLOCKS)] Block[,,]   blocks;
            Lines?                      lines;
        }

        /// The stream of samples without gaps began, or changed its scale: all the StreamData after it are taken so.
        class StreamStart
        {
            uint                      tick_hz;
            uint                      period;
            [D(MAX_SLOTS)] Slot[,,]   slots;    // none: the stream of the lines alone
            SampleFormat              format;
            [MinMax(1, 65_536)] uint  divisor;
            uint                      lines;    // bit n: the line n is in LinesData
            [MinMax(0, 32)] byte      width;
        }

        /// The place of a chunk in the stream: the groups since it began, lost ones too.
        class StreamPosition : HeaderFor<(StreamData, LinesData, Lost)>
        {
            [MinMax(0, 0x1F_FFFF_FFFF_FFFE)] ulong first;
        }

        class StreamData
        {
            [D(MAX_STREAM_BYTES)] Binary[,,]                       codes;
            [D(MAX_STREAM_BYTES), MinMax(-8, 7)] sbyte[,,]?        sixteenths;
        }

        class LinesData
        {
            [D(MAX_STREAM_BYTES)] Binary[,,] bits;
        }

        /// Groups of the stream that were not sent.
        class Lost
        {
            uint count;
        }

        /// The measurements of one channel on what is shown. Absent: cannot be measured.
        class Measurements
        {
            [MinMax(0, 31)] byte  channel;
            Frequency?            frequency_hz;
            Percent?              duty_percent;
            float?                max_v;
            float?                min_v;
            float?                amplitude_v;
            float?                average_v;
            float?                rms_v;
        }

        class MeterReading
        {
            MeterFunction  measures;
            Unit           unit;
            float?         value;    // in the unit; absent: overload or no reading
            float?         relative; // to this value
            bool           overload;
            bool           hold;
        }

        class CounterReading
        {
            [MinMax(0, 31)] byte  channel;
            Frequency             hertz;
            ulongJS               edges;
            uint                  gate_us;
        }

        /// A long record of one channel: for each interval the lowest, the mean and the highest value; NaN - nothing.
        class LogPoints
        {
            [MinMax(0, 31)] byte          channel;
            Unit                          unit;
            UnixMs                        start_ms;    // of the record, Unix time
            uint                          interval_ms;
            uint                          first;       // the number of the first interval of this pack
            [D(MAX_POINTS)] float[,,]     min;
            [D(MAX_POINTS)] float[,,]     avg;
            [D(MAX_POINTS)] float[,,]     max;
        }

        /// When what follows was taken.
        class TimeMark
        {
            UnixMs unix_ms;
        }

        /// What a person or a program noted on the data before it: a moment, a span, a level, a band or an area.
        class Note
        {
            [D(+MAX_NAME)] string    by;
            UnixMs                   unix_ms;
            [D(+MAX_TEXT)] string    text;
            [MinMax(0, 31)] byte?    channel;
            double?                  from_s;   // from the trigger of the capture
            double?                  to_s;
            float?                   low_v;
            float?                   high_v;
        }

        // ------------------------------------------------------------------------------------------------- orders

        /// Ask for Signature, Passport, Health and every settings group, once.
        class GetState { }

        /// What the instrument sends by itself. Send only the fields to change.
        class Subscription
        {
            bool?  captures;
            bool?  measurements;
            bool?  stream;
            bool?  settings;
            bool?  health;
            bool?  readings;     // of the meter and the counter
        }

        enum Action { AutoSet, AutoZero, ForceTrigger, SaveSettings, ResetSettings, PowerOff, Beep, }

        class Do
        {
            Action action;
        }

        enum Fault { Unsupported, Busy, WrongScreen, Conflict, Failed, }

        class Problem
        {
            Fault                    fault;
            [D(+MAX_TEXT)] string?   text;
        }

        // ---------------------------------------------------------------------------------------------- data file

        /**
            What a viewer writes to a data file and what viewers tell each other: one connection, the same packs.

            A data file, .adh, is packs one after another: Signature first, then Passport, then the settings and the data
            in any order and number. A viewer writes it and reads it.

            Viewers also meet at the gateway: what one of them says reaches all the others. A viewer of a person shows
            what another one says, a viewer of an AI points at a place with a Note, a viewer that records takes orders.
            The one that shows what it sees sends the capture, in the packs of a data file, and the Note behind it,
            all in one message: a Signature begins what is shown, the Note ends it.
        */
        interface DataFile : Connects<Viewer, Viewer>
        {
            [_____lr_____<(Signature, Passport, Health, Horizontal, Channel, Trigger, Generator, LogicSetup, Meter, Capture, StreamStart, StreamData, LinesData, Lost, Measurements, MeterReading, CounterReading, LogPoints, TimeMark, Note,
                Problem, Viewer.Record, Viewer.StopRecording, Viewer.ListRecordings, Viewer.Recording, Viewer.Recordings)>/*ÿ*/]
            struct Start { }
        }

        // ---------------------------------------------------------------------------------------------- types of the project
        // Ranged: a number of TypeScript, not a BigInt, and only as many bytes as the range needs.

        /// A moment: milliseconds of Unix time.
        public class UnixMs { [MinMax(0, 0xFFFF_FFFF_FFFF)] ulong TYPEDEF; }

        /// A frequency of a generator, millihertz: up to 1 GHz.
        public class MilliHertz { [MinMax(0, 1_000_000_000_000)] ulong TYPEDEF; }

        /// A duration, nanoseconds: up to 1000 s.
        public class Nanoseconds { [MinMax(0, 1_000_000_000_000)] ulong TYPEDEF; }

        /// A measured frequency, hertz, 0.001 Hz steps.
        public class Frequency { [Decimal(12, 3)] decimal TYPEDEF; }

        /// Percent, 0.1 steps.
        public class Percent { [Decimal(4, 1)] decimal TYPEDEF; }

        // ----------------------------------------------------------------------------------------- hosts and links
        // A host for each type of instrument and one for the viewer. An instrument keeps the packs it has: they are declared
        // inside its host, and those several instruments have word for word are declared once, before the hosts. A link
        // carries what the instrument sends and receives, the format of the data file stays as it was.

        /**
            The viewer: one page and one tool for all the instruments.
            <see cref = 'InCS'/>
            <see cref = 'InTS'/>
        */
        struct Viewer : Host
        {
            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 100;

            // To the viewer that records. It answers every order with Recording, a refused one with Problem.

            /// Record the instrument. No `name`: one made of the date and the time.
            public class Record
            {
                [D(+MAX_NAME)] string? name;
                uint?                  seconds; // stops by itself after them
            }

            public class StopRecording { }

            public class ListRecordings { }

            /// From the viewer that records: what it records, no `name` - nothing. Sent at the start, at the end, each second.
            public class Recording
            {
                [D(+MAX_NAME)] string? name;
                double                 seconds;
                ulong                  bytes;
                ushort                 port; // the recordings over HTTP: /records/<name> of this port, of the computer of the recorder
            }

            public class Stored
            {
                [D(+MAX_NAME)] string name;
                ulong                 bytes;
                UnixMs                written_ms;
            }

            /// The recordings kept, the newest first.
            public class Recordings
            {
                [D(MAX_LISTED)] Stored[,,] files;
            }

            // ----------------------------------------------------------------------------- the settings of the viewer

            // What the user chose in the viewer is kept by the browser, one pack a group, and carried to another browser as
            // a settings file: the connection SettingsFile. A group that was released does not change any more - what is
            // new goes into a new pack -, so every version takes the groups it knows and leaves the others alone. The
            // container never changes: Signature, then KeptItem packs, or one KeptSealed with them under a password.

            /// Signature.instrument of a settings file.
            const string SETTINGS_FILE = "AdHocScope settings";
            /// The bytes of the pack of one group, at most.
            const int MAX_KEPT = 1 << 17;
            /// The bytes of the groups of a file under a password, at most.
            const int MAX_SEALED = 1 << 26;
            /// The bytes of a record of the reference library that one KeptRecord carries.
            const int RECORD_CHUNK = 1 << 16;

            /// One group of settings: the bytes of its pack.
            public class KeptItem
            {
                [D(MAX_KEPT)] Binary[,,] pack;
            }

            /// The KeptItem packs of a file as bytes, sealed with AES-256-GCM under a key made of a password by
            /// PBKDF2-HMAC-SHA-256.
            public class KeptSealed
            {
                [D(16)] Binary[]           salt;
                uint                       iterations;
                [D(12)] Binary[]           nonce;
                [D(MAX_SEALED)] Binary[,,] items;  // the tag at its end
            }

            public enum DateForm { Browser, YMD, DMYdot, DMYslash, MDYslash, }

            public enum HourForm { Browser, H24, H12, }

            /// The page: its languages, its dates, what of it is open.
            public class KeptPage
            {
                [D(+8)] string?            language;        // of the words; "" - the browser's
                [D(+8)] string?            voice_language;
                DateForm?                  date;
                HourForm?                  hours;
                bool?                      say_aloud;
                bool?                      panel_stowed;
                [D(32, +16)] string[,,]?   open_folds;      // of the system and the tools sheets
                [D(3)] byte[,,]?           measurements;    // the three under the screen: places in the list of the page
            }

            /// The gateways reached before, the newest first. An address may carry the key of its gateway.
            public class KeptGateways
            {
                [D(8, +MAX_TEXT)] string[,,] addresses;
            }

            /// The instrument whose screen the page shows.
            public class KeptInstrument
            {
                [D(+MAX_NAME)] string instrument;
            }

            /// One input of KeptPanel. volts_div, coupling and probe are places in the lists of the instrument.
            public class KeptChannel
            {
                byte       volts_div;
                short      offset;     // where 0 V stands from the middle of the screen, 1/25 of a division
                byte       coupling;
                byte       probe;
                Smoothing  smoothing;
                float?     threshold;  // of the logic line made of this input, volts; absent: found by itself
            }

            /// The front panel of one instrument, as the viewer has it.
            public class KeptPanel
            {
                [D(+MAX_NAME)] string             instrument;
                uint                              inputs;        // bit n: the input n is taken
                uint                              lines;         // bit n: the line n is taken
                byte                              acquire;
                byte                              time_div;
                ushort                            position;      // of the trigger, screen columns
                [D(MAX_CHANNELS)] KeptChannel[,,] channels;
                byte                              active;        // the input the knobs are of
                bool                              digital_focus;
                float                             level;         // of the trigger, volts at the input
                byte                              source;
                bool                              digital;       // the trigger watches the line logic_bit
                byte                              edge;
                byte                              trigger_type;
                byte                              trigger_mode;
                byte                              logic_bit;
                uint?                             lines_before;  // the lines taken before all were let go
            }

            /// The large voltmeter over the screen.
            public class KeptVoltmeter
            {
                bool                           on;
                [MinMax(20, 100)] byte         width;  // of the screen, percent
                [MinMax(0, 0xFF_FFFF)] uint?   color;  // 0xRRGGBB; absent: that of the channel
            }

            /// The limits of the voltage watchdog, volts; absent - no limit.
            public class KeptWatchdog
            {
                float? below;
                float? above;
            }

            public enum LiveData { Signal, Trend, }

            /// The live data for Excel.
            public class KeptLive
            {
                LiveData what;
                ushort   rows;
                byte     minutes;  // between refreshes
            }

            /// An option of an analysis of the signal, as it was chosen or typed.
            public class AnalysisOption
            {
                [D(+32)] string       analysis;
                [D(+32)] string       option;
                [D(+MAX_TEXT)] string value;
            }

            public class KeptAnalysis
            {
                [D(+32)] string?                chosen;
                [D(256)] AnalysisOption[,,]     options;
            }

            /// What the analysis of one instrument looks at.
            public class KeptSources
            {
                [D(+MAX_NAME)] string instrument;
                [D(+MAX_NAME)] string first;
                [D(+MAX_TEXT)] string first_typed;
                [D(+MAX_NAME)] string second;
                [D(+MAX_TEXT)] string second_typed;
                bool                  every_capture;
            }

            /// The math trace of one instrument.
            public class KeptMath
            {
                [D(+MAX_NAME)] string instrument;
                [D(+MAX_TEXT)] string expression;  // "" - off
                bool                  spectrum;    // the spectrum is of the math trace
                double?               per_div;     // the scale as set by hand; absent: found by itself
                double?               zero;        // divisions from the middle
            }

            public class XyAxis
            {
                [D(+16)] string       choice;
                [D(+MAX_TEXT)] string expression;
            }

            /// The XY view of one instrument.
            public class KeptXY
            {
                [D(+MAX_NAME)] string instrument;
                XyAxis                x;
                XyAxis                y;
                float                 persistence;  // seconds; 0 - off, infinity - for good
            }

            public enum Shown { Frames, Stream, XY, }

            /// What of the screen of one instrument is shown.
            public class KeptView
            {
                [D(+MAX_NAME)] string instrument;
                Shown                 shown;
                bool                  spectrum;
                [D(4)] double[]?      cursors;    // the cursor lines: two times, seconds from the trigger, and two heights, divisions
                uint?                 stream_hz;
                float?                window_s;   // of the stream view; 0 - all of it
            }

            /// The line of one wire of a protocol; -1 - not connected.
            public class WireChoice
            {
                [D(+16)] string protocol;
                byte            wire;
                sbyte           line;
            }

            /// How the words of a line are read on one instrument.
            public class KeptDecoder
            {
                [D(+MAX_NAME)] string   instrument;
                [D(+16)] string         protocol;    // "" - told by the line itself
                [D(64)] WireChoice[,,]  wires;
                [MinMax(0, 3)] byte?    spi_mode;    // absent: found by itself
                bool                    lsb_first;
                [D(+MAX_TEXT)] string   wanted;      // the words waited for
                bool                    only_first;
            }

            /// A waveform drawn with a finger for a generator, one period: the instrument does not tell it back.
            public class KeptWave
            {
                [D(+MAX_NAME)] string instrument;
                [MinMax(0, 3)] byte   generator;
                [D(256)] Binary[]     period;      // 0 .. 255 of the swing
            }

            /// The sweep of the frequency response: hertz from and to as typed, points per decade.
            public class KeptBode
            {
                float? from_hz;
                float? to_hz;
                byte   per_decade;
            }

            /// The reference sweep of the frequency response.
            public class KeptBodeReference
            {
                [D(1024)] float[,,] hz;
                [D(1024)] float[,,] volts;  // the amplitude of the driving frequency at each
            }

            /// The long recorder and the records of the reference library to come.
            public class KeptRecorders
            {
                float log_interval_s;
                float reference_s;
                uint  reference_hz;
                float tolerance;       // 0.05 - 5 %
                UnixMs? reference_made;  // the record of the library to compare with, by the time it was made
            }

            /// Segments and averaging in the memory of the instrument.
            public class KeptSequence
            {
                bool    average;
                ushort? segments;
                uint?   captures;    // of a mean
                byte?   positions;
                ushort? samples;     // of a record; absent: as it is
                float?  holdoff_ms;
                bool    circular;
            }

            /// The keys of the encrypted LAN link of one instrument ( VDS3102.PairKeys ). A secret: a settings file holds it
            /// only when the user asks for it.
            public class KeptLanKey
            {
                [D(32)] Binary[] viewer_secret;
                [D(32)] Binary[] device_public;
                UnixMs           made_ms;
            }

            /// A record of the reference library; the KeptRecord packs behind it carry its data file.
            public class KeptReference
            {
                [D(+MAX_TEXT)] string name;
                UnixMs                made_ms;
                float                 seconds;
                uint                  edges;
                uint                  bytes;    // of the data file
            }

            public class KeptRecord
            {
                [D(RECORD_CHUNK)] Binary[,,] bytes;
            }

            /// One zoom window over a part of the record.
            public class ZoomWindow
            {
                [MinMax(1, 8)] byte Number;      // the number on its frame and on its lines
                double              from_s;      // the part of the record, seconds from the trigger
                double              to_s;
                float               view_from;   // what of the part the window shows, as shares of it
                float               view_to;
                float               x;           // where the window stands: shares of the page it lies on, or of the desktop
                float               y;
                float               width;
                float               height;
            }

            /// The zoom windows of one instrument.
            public class KeptZoom
            {
                [D(+MAX_NAME)] string instrument;
                [D(8)] ZoomWindow[,,] windows;
            }

            /// How far around the capture the limits of a mask are made, for the mask test of one instrument.
            public class KeptMask
            {
                [D(+MAX_NAME)] string instrument;
                float vertical_div;     // above and below the trace
                float horizontal_div;   // left and right of it
            }

            /// The colours the user chose for the beams of one instrument.
            public class KeptBeams
            {
                [D(+MAX_NAME)] string       instrument;
                [D(MAX_CHANNELS)] uint[,,]  colors;     // by input, 0xRRGGBB; 0 or past the end - the colour it has by itself
            }

            /**
                What each instrument can. The viewer knows which instrument it talks with by the link the instrument chose
                ( its byte of ViewerPort ) and builds its controls from the set of that name. A list is in the order of the
                value the instrument's own packs carry; a name in none of the lists of an instrument - it has no such thing.
                Declared here, the constants reach the viewer alone: the instruments do not carry them.
            */
            struct Instruments
            {
                /**
                    INPUT_RANGE_UV is that of the bare board; a front end tells its own in Info.range_mv. AC coupling and
                    the probe are the viewer's. The record depends on what is taken: one input, both, logic, mixed.
                */
                struct STM32F103
                {
                    const string INSTRUMENT = "STM32F103 Blue Pill";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7" };
                    static uint[] INPUT_RANGE_UV = { 3300000 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static ulong[] PS_PER_DIV = { 1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000,
                        200000000, 500000000, 1000000000, 2000000000, 5000000000, 10000000000, 20000000000, 50000000000,
                        100000000000, 200000000000, 500000000000, 1000000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 6000 };
                    const ulong MAX_RATE_HZ = 5142857;
                    const uint MAX_STREAM_HZ = 6000000;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Square" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 36000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 3300;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = false;
                }

                /**
                    A place in CHANNELS is a bit of Horizontal.inputs. Rate and record depend on the inputs, gains, wiring and
                    overclock: the instrument tells what it took. The generator here is the analog one ( PB12 ); the square one
                    ( PA15 ) goes to 85 MHz.
                */
                struct STM32G474
                {
                    const string INSTRUMENT = "STM32G474";
                    static string[] CHANNELS = { "A0", "A1", "A2", "A3", "A4", "A5", "A6", "A7", "A8", "A9", "B0", "B1",
                        "B2", "B11", "B12", "B13", "B14", "B15", "C4" };
                    static string[] LINES = { "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9", "D10", "D11",
                        "D12", "D13", "D14", "D15" };
                    static uint[] INPUT_RANGE_UV = { 3300000, 1650000, 825000, 412500, 206250, 103125, 51563 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static ulong[] PS_PER_DIV = { 1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000,
                        200000000, 500000000, 1000000000, 2000000000, 5000000000, 10000000000, 20000000000, 50000000000,
                        100000000000, 200000000000, 500000000000, 1000000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 49152 };
                    const ulong MAX_RATE_HZ = 5312500;
                    const uint MAX_STREAM_HZ = 30000000;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Triangle", "Sawtooth", "Square", "Noise", "DC", "Custom" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 7000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 0;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = false;
                }

                /**
                    Places as of the STM32G474; "" - this chip has no such input. The generator here is the analog one ( PB1 ).
                */
                struct STM32G431
                {
                    const string INSTRUMENT = "STM32G431";
                    static string[] CHANNELS = { "A0", "A1", "A2", "A3", "A4", "A5", "A6", "A7", "", "", "B0", "B1",
                        "B2", "B11", "B12", "", "B14", "B15", "C4" };
                    static string[] LINES = { "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9", "D10", "D11",
                        "D12", "D13", "D14", "D15" };
                    static uint[] INPUT_RANGE_UV = { 3300000, 1650000, 825000, 412500, 206250, 103125, 51563 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static ulong[] PS_PER_DIV = { 1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000,
                        200000000, 500000000, 1000000000, 2000000000, 5000000000, 10000000000, 20000000000, 50000000000,
                        100000000000, 200000000000, 500000000000, 1000000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 7168 };
                    const ulong MAX_RATE_HZ = 5312500;
                    const uint MAX_STREAM_HZ = 30000000;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Triangle", "Sawtooth", "Square", "Noise", "DC", "Custom" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 7000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 0;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = false;
                }

                /**
                    The ZT706S too ( Info.model ). The generator is that of the ZT703S, its highest frequency depends on the
                    shape; the amplitude in millivolts is that of the ZT706S.
                */
                struct ZT703S
                {
                    const string INSTRUMENT = "ZOYI ZT703S";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "CH1", "CH2" };
                    static uint[] UV_PER_DIV = { 20000, 40000, 50000, 100000, 200000, 500000, 1000000, 2000000, 2500000,
                        5000000, 10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100, 200, 500, 1000, 2000, 5000, 10000, 100000 };
                    static string[] COUPLINGS = { "DC", "AC" };
                    static ulong[] PS_PER_DIV = { 10000, 25000, 50000, 100000, 250000, 500000, 1000000, 2000000,
                        5000000, 10000000, 20000000, 50000000, 100000000, 200000000, 500000000, 1000000000, 2000000000,
                        5000000000, 10000000000, 20000000000, 50000000000, 100000000000, 200000000000, 500000000000,
                        1000000000000, 2000000000000, 5000000000000, 10000000000000, 20000000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 65536, 131072, 262144, 524288 };
                    const ulong MAX_RATE_HZ = 200000000;
                    const uint MAX_STREAM_HZ = 0;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge", "Width", "Runt", "Transition", "Video" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Square", "Triangle", "HalfSine", "PositiveSine", "Sawtooth",
                        "Custom" };
                    const ulong GEN_MIN_MHZ = 1;
                    const ulong GEN_MAX_MHZ = 1000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 0;
                    const ushort GEN_MAX_AMPLITUDE_MV = 5000;
                    static string[] METER_FUNCTIONS = { "VoltsDC", "VoltsAC", "Resistance", "Continuity", "Diode",
                        "Capacitance", "AmperesDC", "AmperesAC", "MilliVoltsDC", "MilliVoltsAC", "MilliAmperesDC",
                        "MilliAmperesAC", "TemperatureC", "Loop4to20mA" };
                    static string[] KEYS = { "F1", "F2", "F3", "F4", "Menu", "Up", "Down", "Left", "Right", "Mode",
                        "HoldSave", "AutoRange", "Relative" };
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = true;
                    const bool DRIVE = true;
                    const bool BATTERY = true;
                    const bool COUNTER = true;
                }

                /**
                    The record is not chosen: it follows the time base. The probe is the viewer's.
                */
                struct DSO5012H
                {
                    const string INSTRUMENT = "FNIRSI 5012H";
                    static string[] CHANNELS = { "CH1" };
                    static string[] LINES = { "Logic" };
                    static uint[] UV_PER_DIV = { 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000, 10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "DC", "AC" };
                    static ulong[] PS_PER_DIV = { 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000, 10000000,
                        20000000, 50000000, 100000000, 200000000, 500000000, 1000000000, 2000000000, 5000000000,
                        10000000000, 20000000000, 50000000000, 100000000000, 200000000000, 500000000000 };
                    const byte DIVISIONS_X = 12;
                    const byte DIVISIONS_Y = 10;
                    static uint[] RECORD_LENGTHS = { 32768, 131072 };
                    const ulong MAX_RATE_HZ = 125000000;
                    const uint MAX_STREAM_HZ = 0;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling", "Either" };
                    const bool FORCE_TRIGGER = false;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = true;
                    const bool COUNTER = false;
                }

                /**
                    The rate follows the time base. The stream takes the rates of StreamRate only.
                */
                struct DSO510
                {
                    const string INSTRUMENT = "FNIRSI DSO-510";
                    static string[] CHANNELS = { "CH1" };
                    static string[] LINES = { "Logic" };
                    static uint[] UV_PER_DIV = { 10000, 20000, 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000,
                        10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "AC", "DC" };
                    static ulong[] PS_PER_DIV = { 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000, 10000000,
                        20000000, 50000000, 100000000, 200000000, 500000000, 1000000000, 2000000000, 5000000000,
                        10000000000, 20000000000, 50000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 4800 };
                    const ulong MAX_RATE_HZ = 48000000;
                    const uint MAX_STREAM_HZ = 500000;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Square", "Triangle", "Sawtooth", "DC", "HalfSine",
                        "FullWaveSine", "ExpRise", "ExpFall", "Custom" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 50000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 100;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3000;
                    static string[] KEYS = { "Power", "Run", "Up", "Down", "Mode", "Auto", "WheelRight", "WheelPress",
                        "WheelLeft" };
                    const bool FORCE_TRIGGER = false;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = true;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = true;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = true;
                    const bool BATTERY = true;
                    const bool COUNTER = false;
                }

                /**
                    The stream is the roll: from 100 ms/div, set by the time base.
                */
                struct DSOTC3
                {
                    const string INSTRUMENT = "FNIRSI DSO-TC3";
                    static string[] CHANNELS = { "CH1" };
                    static string[] LINES = { "Logic" };
                    static uint[] UV_PER_DIV = { 10000, 20000, 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000,
                        10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "AC", "DC" };
                    static ulong[] PS_PER_DIV = { 1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000,
                        200000000, 500000000, 1000000000, 2000000000, 5000000000, 10000000000, 20000000000, 50000000000,
                        100000000000, 200000000000, 500000000000, 1000000000000, 2000000000000, 5000000000000,
                        10000000000000 };
                    const byte DIVISIONS_X = 12;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 600 };
                    const ulong MAX_RATE_HZ = 10285714;
                    const uint MAX_STREAM_HZ = 250;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Square", "Pulse", "Triangle", "Sawtooth", "DC" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 100000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 10;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    static string[] KEYS = { "Back", "Select", "Up", "Down", "Plus", "Minus", "SelectHold" };
                    const bool FORCE_TRIGGER = false;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = false;
                }

                /**
                    The ranges are nominal, the true ones come in Info.uv_per_code. PS_PER_DIV is the viewer's: the instrument is
                    told a rate and a length. The coupling is a mechanical switch.
                */
                struct DSO150
                {
                    const string INSTRUMENT = "DSO150";
                    static string[] CHANNELS = { "CH1" };
                    static string[] LINES = { "D0" };
                    static uint[] INPUT_RANGE_UV = { 0, 208805, 417611, 835221, 2088053, 4176106, 8352212, 20880531,
                        41761062, 83522124, 208805310, 417610619 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "GND", "DC", "AC" };
                    static ulong[] PS_PER_DIV = { 1000000, 2000000, 5000000, 10000000, 20000000, 50000000, 100000000,
                        200000000, 500000000, 1000000000, 2000000000, 5000000000, 10000000000, 20000000000, 50000000000,
                        100000000000, 200000000000, 500000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 4400 };
                    const ulong MAX_RATE_HZ = 5142857;
                    const uint MAX_STREAM_HZ = 5142857;
                    static string[] TRIGGER_MODES = { "Free", "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling", "Either" };
                    static string[] WAVEFORMS = { "Square" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 1000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 100;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    static string[] KEYS = { "VDiv", "SecDiv", "Trigger", "Ok", "Knob", "TurnLeft", "TurnRight" };
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = false;
                }

                /**
                    The first 11 time bases are roll ( a stream, no captures ).
                */
                struct FNIRSI1013D
                {
                    const string INSTRUMENT = "FNIRSI 1013D";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "CH1", "CH2" };
                    static uint[] UV_PER_DIV = { 5000000, 2500000, 1000000, 500000, 200000, 100000, 50000 };
                    static uint[] PROBE_TENTHS = { 5, 10, 100, 200, 500, 1000, 10000 };
                    static string[] COUPLINGS = { "DC", "AC" };
                    static ulong[] PS_PER_DIV = { 50000000000000, 20000000000000, 10000000000000, 5000000000000,
                        2000000000000, 1000000000000, 500000000000, 200000000000, 100000000000, 50000000000,
                        20000000000, 200000000000, 100000000000, 50000000000, 20000000000, 10000000000, 5000000000,
                        2000000000, 1000000000, 500000000, 200000000, 100000000, 50000000, 20000000, 10000000, 5000000,
                        2000000, 1000000, 500000, 200000, 100000, 50000, 20000, 10000, 5000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 1024, 2048, 4096, 8192, 16382 };
                    const ulong MAX_RATE_HZ = 200000000;
                    const uint MAX_STREAM_HZ = 5000000;
                    static string[] TRIGGER_MODES = { "Auto", "Single", "Normal" };
                    static string[] TRIGGER_TYPES = { "Edge", "PulseWidth", "NthEdge", "Timeout" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Square" };
                    const ulong GEN_MIN_MHZ = 24;
                    const ulong GEN_MAX_MHZ = 25000000000;
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = true;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = true;
                    const bool DRIVE = true;
                    const bool BATTERY = true;
                    const bool COUNTER = true;
                }

                /**
                    Hardware 4.0 ( Info.hw40 ) is slower. The stream is the slow roll.
                */
                struct FNIRSI2C23T
                {
                    const string INSTRUMENT = "FNIRSI 2C23T";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "CH1", "CH2" };
                    static uint[] UV_PER_DIV = { 20000, 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000,
                        10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "AC", "DC" };
                    static ulong[] PS_PER_DIV = { 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000, 10000000,
                        20000000, 50000000, 100000000, 200000000, 500000000, 1000000000, 2000000000, 5000000000,
                        10000000000, 20000000000, 50000000000, 100000000000, 200000000000, 500000000000, 1000000000000,
                        2000000000000, 5000000000000, 10000000000000 };
                    const byte DIVISIONS_X = 12;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 2048, 4096 };
                    const ulong MAX_RATE_HZ = 50000000;
                    const uint MAX_STREAM_HZ = 500;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single", "Free" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Square", "Sawtooth", "HalfSine", "FullWaveSine",
                        "PositiveStep", "ReverseStep", "ExpRise", "ExpFall", "DC", "MultiAudio", "SinkerPulse",
                        "Lorentz", "Triangle", "Noise", "Custom" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 2000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 100;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    static string[] METER_FUNCTIONS = { "Auto", "VoltsDC", "VoltsAC", "Resistance", "Diode",
                        "Capacitance", "LiveWire", "Continuity", "TemperatureC", "AmperesAC", "AmperesDC",
                        "MilliAmperesAC", "MilliAmperesDC", "TemperatureF" };
                    static string[] KEYS = { "Move", "F2", "F3", "F4", "Auto", "Menu", "Left", "Right", "Up", "Down",
                        "Ok", "CH1", "CH2", "Save" };
                    const bool FORCE_TRIGGER = false;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = true;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = true;
                    const bool BATTERY = true;
                    const bool COUNTER = false;
                }

                /**
                    The ranges are those of CH1; the values in use come in Info.ch1_volts_per_code and ch2_volts_per_code.
                */
                struct FNIRSI2C53T
                {
                    const string INSTRUMENT = "FNIRSI 2C53T";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "CH1", "CH2" };
                    static uint[] INPUT_RANGE_UV = { 103117, 204314, 508723, 1005312, 2001920, 5099520, 10145280,
                        20108800, 49536000, 98355200 };
                    static uint[] PROBE_TENTHS = { 10, 100 };
                    static string[] COUPLINGS = { "DC", "AC" };
                    static ulong[] PS_PER_DIV = { 256000, 256000, 256000, 256000, 256000, 640000, 1280000, 2560000,
                        6400000, 12800000, 25600000, 64000000, 128000000, 256000000, 640000000, 1280000000, 2560000000,
                        6400000000, 12800000000, 25600000000, 64000000000 };
                    const byte DIVISIONS_X = 10;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 1024 };
                    const ulong MAX_RATE_HZ = 125000000;
                    const uint MAX_STREAM_HZ = 0;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling" };
                    static string[] WAVEFORMS = { "Sine", "Square", "Triangle", "Sawtooth", "FullWaveSine", "HalfSine",
                        "Pulse", "Noise", "Custom" };
                    const ulong GEN_MIN_MHZ = 100;
                    const ulong GEN_MAX_MHZ = 25000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 0;
                    const ushort GEN_MAX_AMPLITUDE_MV = 3300;
                    static string[] METER_FUNCTIONS = { "VoltsDC", "VoltsAC", "MilliAmperesDC", "AmperesDC",
                        "MilliAmperesAC", "AmperesAC", "Resistance", "Continuity", "Diode", "Capacitance",
                        "TemperatureC" };
                    static string[] KEYS = { "CH1", "CH2", "Move", "Select", "Trigger", "Prm", "Auto", "Save", "Menu",
                        "Up", "Down", "Left", "Right", "Ok", "Power" };
                    const bool FORCE_TRIGGER = false;
                    const bool AUTO_SET = false;
                    const bool SAVE_SETTINGS = true;
                    const bool FIRMWARE_UPDATE = true;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = true;
                    const bool COUNTER = false;
                }

                struct VDS3102
                {
                    const string INSTRUMENT = "OWON VDS3102";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static uint[] UV_PER_DIV = { 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000, 1000000,
                        2000000, 5000000 };
                    static uint[] PROBE_TENTHS = { 10, 100, 1000, 10000 };
                    static string[] COUPLINGS = { "DC", "AC", "GND" };
                    static ulong[] PS_PER_DIV = { 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000, 1000000,
                        2000000, 5000000, 10000000, 20000000, 50000000, 100000000, 200000000, 500000000, 1000000000,
                        2000000000, 5000000000, 10000000000, 20000000000, 50000000000, 100000000000, 200000000000,
                        500000000000, 1000000000000, 2000000000000, 5000000000000, 10000000000000, 20000000000000,
                        50000000000000, 100000000000000 };
                    const byte DIVISIONS_X = 20;
                    const byte DIVISIONS_Y = 10;
                    static uint[] RECORD_LENGTHS = { 1000, 10000, 100000, 1000000, 10000000 };
                    const ulong MAX_RATE_HZ = 1000000000;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge", "Video", "Slope", "Pulse" };
                    static string[] SLOPES = { "Rising", "Falling" };

                    /**
                        The factory calibration of one instrument, the file as the flash keeps it. It is of that unit
                        alone, so it is empty here: put the file read from yours.
                    */
                    static byte[] FACTORY_CALIBRATION = { };
                    const uint MAX_STREAM_HZ = 0;
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = true;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = false;
                    const bool DRIVE = false;
                    const bool BATTERY = false;
                    const bool COUNTER = true;
                }

                /**
                    The generator: the D models. The roll comes as frames, there is no stream.
                */
                struct Hantek2xx2
                {
                    const string INSTRUMENT = "Hantek 2C42/2C72/2D42/2D72";
                    static string[] CHANNELS = { "CH1", "CH2" };
                    static string[] LINES = { "CH1", "CH2" };
                    static uint[] UV_PER_DIV = { 10000, 20000, 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000,
                        10000000 };
                    static uint[] PROBE_TENTHS = { 10, 100, 1000, 10000 };
                    static string[] COUPLINGS = { "DC", "AC", "GND" };
                    static ulong[] PS_PER_DIV = { 5000, 10000, 20000, 50000, 100000, 200000, 500000, 1000000, 2000000,
                        5000000, 10000000, 20000000, 50000000, 100000000, 200000000, 500000000, 1000000000, 2000000000,
                        5000000000, 10000000000, 20000000000, 50000000000, 100000000000, 200000000000, 500000000000,
                        1000000000000, 2000000000000, 5000000000000, 10000000000000, 20000000000000, 50000000000000,
                        100000000000000, 200000000000000, 500000000000000 };
                    const byte DIVISIONS_X = 12;
                    const byte DIVISIONS_Y = 8;
                    static uint[] RECORD_LENGTHS = { 3072 };
                    const ulong MAX_RATE_HZ = 200000000;
                    const uint MAX_STREAM_HZ = 0;
                    static string[] TRIGGER_MODES = { "Auto", "Normal", "Single" };
                    static string[] TRIGGER_TYPES = { "Edge" };
                    static string[] SLOPES = { "Rising", "Falling", "Either" };
                    static string[] WAVEFORMS = { "Square", "Sawtooth", "Sine", "Trapezoid", "Custom" };
                    const ulong GEN_MIN_MHZ = 1000;
                    const ulong GEN_MAX_MHZ = 25000000000;
                    const ushort GEN_MIN_AMPLITUDE_MV = 0;
                    const ushort GEN_MAX_AMPLITUDE_MV = 5000;
                    static string[] METER_FUNCTIONS = { "VoltsDC", "VoltsAC", "MilliVoltsDC", "Resistance",
                        "Continuity", "Diode", "Capacitance", "AmperesDC", "AmperesAC", "MilliAmperesDC",
                        "MilliAmperesAC" };
                    static string[] KEYS = { "F4", "F3", "F2", "F1", "Menu", "Awg", "Dmm", "Scope", "Enter", "Up",
                        "Left", "Multi", "Auto", "Right", "Down", "Trig", "RunStop", "Time", "Channel" };
                    const bool FORCE_TRIGGER = true;
                    const bool AUTO_SET = true;
                    const bool SAVE_SETTINGS = false;
                    const bool FIRMWARE_UPDATE = false;
                    const bool PAIRING = false;
                    const bool SCREEN_IMAGE = true;
                    const bool DRIVE = false;
                    const bool BATTERY = true;
                    const bool COUNTER = false;
                }
            }
        }

        /// The other end of SettingsFile: the storage of a browser, or a file. It is no program; a host has to name a
        /// language, the code of this one is used nowhere. <see cref='InTS'/>
        struct Store : Host { }

        /**
            A settings file of the viewer: Signature first ( instrument: Viewer.SETTINGS_FILE ), then KeptItem packs, one a
            group, or one KeptSealed with them under a password. The pack inside a KeptItem is of this connection too, and
            the browser keeps each group as those same bytes.
        */
        interface SettingsFile : Connects<Viewer, Store>
        {
            [_____lr_____<(Signature, Viewer.KeptItem, Viewer.KeptSealed, Viewer.KeptPage, Viewer.KeptGateways, Viewer.KeptInstrument, Viewer.KeptPanel, Viewer.KeptVoltmeter, Viewer.KeptWatchdog, Viewer.KeptLive, Viewer.KeptAnalysis, Viewer.KeptSources, Viewer.KeptMath, Viewer.KeptXY, Viewer.KeptView, Viewer.KeptDecoder, Viewer.KeptWave, Viewer.KeptBode, Viewer.KeptBodeReference, Viewer.KeptRecorders, Viewer.KeptSequence, Viewer.KeptLanKey, Viewer.KeptReference, Viewer.KeptRecord, Viewer.KeptZoom, Viewer.KeptMask, Viewer.KeptBeams)>/*ÿ*/]
            struct Start { }
        }

        /**
            STM32G431CBT6: the smaller brother of the STM32G474, two converters of its five. The same packs.
            <see cref = 'InC'/>--
            <see cref = 'STM32G474.Frame'/>
            <see cref = 'STM32G474.Samples'/>
            <see cref = 'InC'/>
        */
        struct STM32G431 : Host { }

        interface STM32G431Link : Connects<STM32G431, Viewer>
        {
            [l____________<(STM32G474.Info, STM32G474.Frame, STM32G474.StreamScale, STM32G474.Samples, STM32G474.Logic, LostSamples, Done, STM32G474.Problem, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*Ā*/]
            [____________r<(GetState, ForceTrigger, Restart, STM32G474.Bootloader, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.WaveTable, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*ÿ*/]
            struct Start { }
        }

        // ----------------------------------------------- instruments with packs of their own: what each one always sent

        // ----------------------------------- declarations that several instruments have word for word

        /// The largest capture file on the drive of the instrument, in bytes.
        const long MAX_CAPTURE_BYTES = 8192;

        /// The most capture files listed in one Captures pack.
        const int MAX_CAPTURES = 128;

        /// How the instants of a capture or a stream are made, when they are asked slower than the converters run.
        public enum BasicAcquire
        {
            Sample,  // the converters run at the rate asked: every reading is an instant
            Average, // they run faster, an instant is the mean of its readings: less noise, finer values
            Peak,    // they run faster, an instant is the lowest and the highest reading: nothing short is lost
        }

        /// How a pack of the digital stream holds its instants.
        public enum LogicCode
        {
            Packed, Edges,
        }

        /// Analog input.
        public enum TwoChannels
        {
            CH1, CH2,
        }

        /// When a capture is shown.
        public enum BasicTriggerMode
        {
            Auto,   // trigger, or show the capture anyway
            Normal, // only on a trigger
            Single, // one trigger, then stop
        }

        /// Slope of the signal at the trigger level.
        public enum Edge
        {
            Rising, Falling,
        }

        /// Samples of the stream that were not sent: the link or the instrument was too slow.
        public class LostSamples
        {
            uint count;
        }

        /// A command was done.
        public class Done { }

        /// Take one capture now, whatever the trigger says.
        public class ForceTrigger { }

        /// Restart the firmware.
        public class Restart { }

        public enum CouplingDcAc
        {
            DC, AC,
        }

        /// Stop and hold the capture on screen.
        public class Stop { }

        /// Capture now, without waiting for the trigger.
        public class Force { }

        /// Clear the statistics of the multimeter screen.
        public class ResetStatistics { }

        /// Ask for the screen image.
        public class ReadScreen { }

        /// Save the record on screen to the drive, as a RAW.GZ file. A Result of it: the file is written.
        public class SaveCapture { }

        /// Slope of the signal at the trigger level.
        public enum EdgeBoth
        {
            Rising, Falling, Both,
        }

        /// Attenuation of the probe in use. The instrument is not told of it: the Console scales the volts.
        public enum Probe
        {
            X1, X10,
        }

        /// Return every setting to its default, the calibration too.
        public class ResetSettings { }

        /// Vertical scale. The probe factor multiplies it.
        public enum VoltsDiv
        {
            mV10, mV20, mV50, mV100, mV200, mV500, V1, V2, V5, V10,
        }

        /// Input coupling.
        public enum CouplingAcDc
        {
            AC, DC,
        }

        /**
            What the input is used as. The instrument has one input, an analog one: a logic line is made of it by a
            threshold, and a reader of the captures and of the stream makes it the same way.
        */
        public enum Inputs
        {
            Analog, // the oscilloscope only
            Mixed,  // the trace and the logic line of it
            Logic,  // the logic line only: a logic analyzer of one line
        }

        /// How long a key is held.
        public enum Press
        {
            Short, Long,
        }

        /// Volts of the battery, 1 mV steps.
        public class BatteryVolts { [Decimal(4, 3)] decimal TYPEDEF; }

        /// An entry of the list of capture files.
        public class CaptureEntry
        {
            ushort                               file_number; // the number in the file's name
            [MinMax(0, MAX_CAPTURE_BYTES)] uint  bytes;
        }

        /// Reply to ListCaptures: at most MAX_CAPTURES files, the newest first.
        public class Captures
        {
            uint                                free_bytes; // on the drive
            ushort                              older;      // files numbered below the last listed one
            [D(MAX_CAPTURES)] CaptureEntry[,,]  files;
        }

        /// Reply to ReadCapture: the bytes of one capture file, packs as the instrument keeps them on its drive.
        public class CaptureData
        {
            [S(MAX_CAPTURE_BYTES)] File  data;
        }

        /// Choose the time base and the trigger that fit the signal.
        public class AutoSet { }

        /// Measure the zero of every range. The probe tip must be shorted to its ground clip. It takes a minute or two;
        /// until Done nothing else is answered. A signal on the input ends it with Problem ZeroFailed.
        public class AutoZero { }

        /// Store the settings and the auto-zero result now, not only at power-off.
        public class SaveSettings { }

        /// Switch the instrument off. It can be switched on only by its Power key.
        public class PowerOff { }

        /// Sound the buzzer, for example to find the instrument.
        public class Beep
        {
            [MinMax(10, 2000)] ushort duration_ms;
        }

        /// Ask for the list of capture files ( FileSelect ).
        public class ListCaptures { }

        /// Ask for one capture file ( FileSelect ).
        public class ReadCapture { }

        /// Delete one capture file ( FileSelect ).
        public class DeleteCapture { }

        /// A series of a recording: the captures and roll points of one channel, or the readings of the multimeter.
        public enum Trace
        {
            CH1, CH2, Meter,
        }

        /**
            What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
            subscription as it is now. Subscribing sends the present values at once: the capture on screen, the
            reading of the meter, the settings groups, the supply. A new connection is subscribed to nothing; replies
            come without it.
        */
        public class MeterSubscription
        {
            bool? frames;   // Frame of every capture, as fast as the link takes them; Roll in roll mode
            bool? meter;    // MeterReading of every new reading, while the instrument measures
            bool? settings; // a settings group, when it changes
            bool? health;   // Health, when the supply changes
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'STM32F103.Frame'/>
                    <see cref = 'STM32F103.Samples'/>
                    <see cref = 'InC'/>
                */
        struct STM32F103 : Host
        {
            /// The most values of one array of a Frame.
            const int MAX_FRAME = 6144;

            /// The most bytes of the logic samples of a Frame.
            const int MAX_LOGIC = 12288;

            /// The most values in one Samples pack of the stream.
            const int MAX_SAMPLES = 512;

            /// The most input ranges a front end can have.
            const int MAX_RANGES = 8;

            /// Words of the unique id of the chip.
            const int UID_WORDS = 3;

            /// Calibration values: MAX_RANGES for each of the two inputs.
            const int CAL_SIZE = 16;

            /// The TCP port the Gateway listens on by default.
            const int NETWORK_PORT = 8510;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most columns a window of a recording is drawn with: its lines have two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of one window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// What the converters take.
            public enum Mode
            {
                One, Both, Logic, CH2,
            }

            /// What the trigger watches.
            public enum TriggerSource
            {
                CH1, CH2, Logic, // Logic: the bit Trigger.logic_bit of the logic inputs
            }

            /// What and how fast to take. Send only the fields to change.
            public class Horizontal
            {
                Mode?                              mode;
                bool?                              with_logic;       // modes of analog inputs: the eight logic inputs too
                [MinMax(1, 36_000_000)] uint?      rate_hz;          // wished; the Scope takes the nearest it can make
                [MinMax(64, MAX_LOGIC)] ushort?    length;           // samples of a capture, per input
                [MinMax(0, 1000)] ushort?          pretrigger_permille; // part of the capture before the trigger point
                BasicAcquire?                           acquire;          // how the instants are made of what the converters read
            }

            /// One analog input. Send the channel and the fields to change.
            public class Vertical
            {
                TwoChannels                       channel;
                [MinMax(0, MAX_RANGES - 1)] byte? input_range; // index into Info.range_mv
                [MinMax(0, 4095)] ushort?     offset;       // where the front end puts 0 V, ADC code
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode?                 mode;
                TriggerSource?               source;
                Edge?                        edge;
                [MinMax(0, 4095)] ushort?    level;        // ADC code
                [MinMax(0, 4095)] ushort?    hysteresis;   // the signal must go this far back before the next trigger
                [MinMax(0, 7)] byte?         logic_bit;
                bool?                        running;      // acquisition runs; false holds the capture
            }

            /// Square wave generator ( PA8 ). Send only the fields to change.
            public class Generator
            {
                bool?                              on;
                [MinMax(1, 36_000_000)] uint?      frequency_hz;
                [MinMax(0, 1000)] ushort?          duty_permille;
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once. A new connection is subscribed to
                nothing; replies come without it.
            */
            public class Subscription
            {
                bool?                          frames;    // Frame of every capture
                [MinMax(0, 6_000_000)] uint?   stream_hz; // StreamScale, then Samples without gaps ( Lost tells the ones
                                                          // there were ) at about this rate; 0 - no stream. While it runs
                                                          // there are no captures
                bool?                          stream_8_bit; // the stream carries the upper 8 bits only: twice the rate
                bool?                          settings;  // a settings group, when it changes
            }

            /// The calibration of this instrument, kept in its flash as it is. Written by a console, read back on GetState.
            public class Calibration
            {
                bool                   front_end;   // the front end is fitted; false: PA1 and PA3 take 0 .. 3.3 V directly
                [D(CAL_SIZE)] float[] uv_per_code; // microvolts at the input for one ADC code, [channel][range]
                [D(CAL_SIZE)] short[] zero_delta;  // ADC codes to add to Vertical.offset, [channel][range]
            }

            /// Reply to GetState.
            public class Info
            {
                byte                     major;     // firmware version
                byte                     minor;
                byte                     patch;
                [D(UID_WORDS)] uint[]    uid;       // of the chip: the console may keep things per instrument
                [D(MAX_RANGES)] uint[,,] range_mv;  // what the whole ADC scale spans at the input, for each range
                uint                     max_rate_one_hz;  // the highest rate of one input
                uint                     max_rate_both_hz; // of two inputs
                uint                     max_rate_logic_hz;
                ushort                   max_length;       // the longest capture of one input, samples
                uint                     turbo_rate_one_hz;  // the highest rates of Turbo; 0 - there is none
                uint                     turbo_rate_both_hz;
                uint                     turbo_rate_logic_hz;
                uint?                    max_rate_mixed_hz;   // of analog and logic inputs together; absent: not done
                uint?                    turbo_rate_mixed_hz;
            }

            /**
                One capture, stored as it is in a capture file. In mode Both ch1[i] and ch2[i] were taken at the same
                instant; in mode CH2 there is ch2 alone. A capture with the logic inputs along has logic[i] of the same instant too. With Acquire.Peak each instant holds two values in turn: the lowest and the highest.
            */
            public class Frame
            {
                Mode                                mode;
                float                               rate_hz;       // instants per second, as made
                ushort                              trigger_index; // the instant of the trigger point
                bool                                triggered;     // false: Auto mode showed a capture without it
                BasicAcquire                             acquire;       // Peak: two values an instant
                [MinMax(0, MAX_RANGES - 1)] byte    range1;
                [MinMax(0, MAX_RANGES - 1)] byte    range2;
                [MinMax(0, 4095)] ushort            offset1;
                [MinMax(0, 4095)] ushort            offset2;
                [D(MAX_FRAME)] ushort[,,]?          ch1;
                [D(MAX_FRAME)] ushort[,,]?          ch2;
                [D(MAX_LOGIC)] Binary[,,]?          logic;         // bit 0 is PB8
            }

            /// The stream started or changed: all the Samples after this pack are taken with it.
            public class StreamScale
            {
                Mode                             mode;
                float                            rate_hz; // instants per second, as made; 0 - the stream ended
                [MinMax(0, MAX_RANGES - 1)] byte range1;
                [MinMax(0, MAX_RANGES - 1)] byte range2;
                [MinMax(0, 4095)] ushort         offset1;
                [MinMax(0, 4095)] ushort         offset2;
            }

            /// Samples of the stream; the header StreamPosition says where they are in it.
            public class Samples
            {
                [D(MAX_SAMPLES)] ushort[,,]?  codes;  // sixteenths of a code; in mode Both CH1 and CH2 in turn
                [D(MAX_SAMPLES)] Binary[,,]?  high;   // the upper 8 bits ( stream_8_bit ) or the logic inputs; beside codes: the
                                                      // logic inputs of the same instants ( never 8 bit then )
            }

            /**
                Instants of the stream of the logic inputs alone ( Mode.Logic ); the header StreamPosition says the number
                of the first one. Packed: a byte an instant, bit 0 is PB8. Edges: from the lines at the first instant,
                `edges` records in time, one for every line that toggles: the number of the line ( 3 bits ), then the
                instants since the record before ( since the first instant for the first ) as an exp-Golomb code of
                `order`: n zeros, a one, n bits of (gap >> order) + 1 below its highest, then the `order` low bits of the
                gap. The lowest bit of a byte goes first.
            */
            public class Logic
            {
                LogicCode code;
                ushort    instants;
                ushort    lines;     // at the first instant
                ushort    edges;     // records of Edges
                [MinMax(0, 15)] byte order;
                [D(MAX_SAMPLES)] Binary[,,] data;
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    StreamTooFast, // not sent: a stream the link cannot carry goes on, what is missed is in Lost
                    FlashFailed,   // the calibration was not written
                    Busy,
                    NoInstrument,  // told by a gateway that has no instrument: it gives its recordings only
                    NoSuchFile,    // told by a gateway: it has no recording of that name
                    RecordFailed,  // told by a gateway: the recording could not be written
                }
            }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'STM32G474.Frame'/>
                    <see cref = 'STM32G474.Samples'/>
                    <see cref = 'InC'/>
                */
        struct STM32G474 : Host
        {
            /// Samples the capture memory holds, 16 bits each: all channels and converters share it.
            const int CAPTURE_SAMPLES = 49152;

            /// Analog inputs.
            const int INPUTS = 19;

            /// The most bytes of packed 12-bit samples of a Frame.
            const int MAX_PACKED = 73728;

            /// The most bytes of data of one pack of the stream.
            const int MAX_CHUNK = 1536;

            /// The converters of the chip.
            const int CONVERTERS = 5;

            /// Words of the unique id of the chip.
            const int UID_WORDS = 3;

            /// Values of an arbitrary waveform.
            const int MAX_WAVE = 2048;

            /// Intervals of a LogPoints pack of a long recording.
            const int LOG_CHUNK = 1024;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// What a window of a recording can hold at once: the analog inputs and the digital lines.
            const int MAX_SERIES = 35;

            /// The most values of the line of a window of a recording, all its series together.
            const int MAX_VIEW_VALUES = MAX_COLUMNS * 2 * MAX_SERIES;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The analog inputs, named as the board marks the pins; bit n of a mask of inputs is Input n.
            public enum Input
            {
                A0, A1, A2, A3, A4, A5, A6, A7, A8, A9, B0, B1, B2, B11, B12, B13, B14, B15, C4,
            }

            /**
                How far the chip is driven. The converters are rated for 52 MHz when more than one runs, the core for
                170 MHz; beyond that the maker gives no promise: the values get noisier.
            */
            public enum Overclock
            {
                Rated,      // core 170 MHz, converters 42.5 MHz
                Core208,    // core 208 MHz, converters 52 MHz ( converters within their rating )
                Core240,    // core 240 MHz, converters 60 MHz
                Converters, // core 170 MHz, converters 85 MHz
            }

            /**
                The amplifier in the chip between the input and the converter. A higher gain sees a smaller range:
                3.3 V / gain. Inputs A1, A3, A7, B0, B12, B13, B14 have one; the other inputs stay at X1.
            */
            public enum Gain
            {
                X1, X2, X4, X8, X16, X32, X64,
            }

            /// The shape the analog generator ( PB12 ) makes.
            public enum Shape
            {
                Sine, Triangle, Sawtooth, Square, Noise, Dc, Table,
            }

            /// Bits of a sample of the stream.
            public enum StreamBits
            {
                B8, B12,
            }

            /// What and how fast to take. Send only the fields to change.
            public class Horizontal
            {
                [MinMax(0, 524287)] uint?             inputs;              // analog: bit mask of Input
                [MinMax(0, 65535)] uint?              logic;               // digital: bit n - PBn; something of the two is on
                [MinMax(1, 100_000_000)] uint?        rate_hz;             // samples per second wished of an input; the nearest possible is taken
                [MinMax(16, CAPTURE_SAMPLES)] uint?   length;              // samples of the fastest input of a capture
                [MinMax(0, 1000)] ushort?             pretrigger_permille; // part of the capture before the trigger point
                BasicAcquire?                              acquire;
                Overclock?                            overclock;
            }

            /**
                What differs from one assembly of the instrument to another, kept in its flash: which pins are joined by
                wires, each group a bit mask of Input. A signal on a pin of a group is on all of them, and the converters of
                all of them may take it. An empty list: no wires.
            */
            public class Wiring
            {
                [D(CONVERTERS)] uint[,,] joined;
            }

            /// One analog input. Send the input and the fields to change.
            public class Vertical
            {
                Input input;
                Gain? gain;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode?              mode;
                Input?                    source;     // an analog input that is on
                bool?                     digital;    // the trigger watches the digital input logic_bit instead
                Edge?                     edge;
                [MinMax(0, 4095)] ushort? level;      // as the samples show it: after the gain
                [MinMax(0, 4095)] ushort? hysteresis; // the signal must go this far back before the next trigger
                [MinMax(0, 15)] byte?     logic_bit;
                bool?                     running;    // acquisition runs; false holds the capture
            }

            /// Square wave generator ( PA15 ). Send only the fields to change.
            public class Square
            {
                bool?                            on;
                [MinMax(1, 100_000_000)] uint?   frequency_hz;
                [MinMax(0, 1000)] ushort?        duty_permille;
            }

            /**
                Analog generator ( PB12 ): the fast converter from number to voltage of the chip through an amplifier of it.
                Send only the fields to change.
            */
            public class Wave
            {
                bool?                          on;
                Shape?                         shape;
                [MinMax(1, 7_000_000)] uint?   frequency_hz;
                [MinMax(0, 4095)] ushort?      amplitude;     // peak to peak, codes
                [MinMax(0, 4095)] ushort?      offset;        // the middle, codes
                [MinMax(0, 1000)] ushort?      duty_permille; // Square: the high part; Triangle: the rising part
            }

            /// One period of the arbitrary waveform of Shape.Table, codes 0 .. 4095.
            public class WaveTable
            {
                [D(MAX_WAVE)] ushort[,,] values;
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Device answers with the whole
                subscription as it is now. Subscribing sends the present values at once. A new connection is subscribed to
                nothing; replies come without it.
            */
            public class Subscription
            {
                bool?                          frames;      // Frame of every capture
                [MinMax(0, 30_000_000)] uint?  stream_hz;   // StreamScale, then Samples at about this rate until it is set to 0;
                                                            // what the link does not take in time is left out and told by
                                                            // Lost. While it runs there are no captures
                StreamBits?                    stream_bits;
                bool?                          settings;    // a settings group, when it changes
            }

            /**
                The calibration of this instrument, kept in its flash as it is. Written by a console, read back on GetState.
                The voltage at the input = ( corrected code - zero_code ) * uv_per_code; corrected code = ( code of the
                converter - converter_offset ) * converter_gain, with the gain of Vertical divided out of uv_per_code.
                An empty calibration ( all zero ): uv_per_code from Info.vdda_mv, zero_code 0, converters as they are.
            */
            public class Calibration
            {
                [D(INPUTS)] float[]     uv_per_code;      // microvolts at the input for one code at gain 1, [Input]
                [D(INPUTS)] float[]     zero_code;        // the code that reads 0 V at gain 1, [Input]
                [D(CONVERTERS)] float[] converter_offset; // codes, [ADC1 .. ADC5]
                [D(CONVERTERS)] float[] converter_gain;   // 1.0 for none, [ADC1 .. ADC5]
            }

            /// Reply to GetState.
            public class Info
            {
                byte                      major;          // firmware version
                byte                      minor;
                byte                      patch;
                [D(UID_WORDS)] uint[]     uid;            // of the chip: the console may keep things per instrument
                uint                      hse_hz;         // of the crystal as measured; 0 - none, the core runs from its RC
                ushort                    vdda_mv;        // of the analog supply, measured: it is the reference of the converters
            }

            /// One capture, stored as it is in a capture file.
            public class Frame
            {
                BasicAcquire                          acquire;    // Peak: a sample is two values, lowest and highest
                Overclock                        overclock;
                uint                             tick_hz;    // ticks a second
                float                            rate_hz;    // samples per second of the fastest input, as made
                bool                             triggered;  // false: Auto mode showed a capture without it
                ushort                           scale;      // codes = value / scale
                [MinMax(0, 524_287)] uint        inputs;     // bit mask of Input: what is in it

                // one entry for each input of `inputs`, in the order of Input
                [D(INPUTS)] uint[,,]?            period;     // ticks from a sample to the next
                [D(INPUTS)] longJS[,,]?          first;      // ticks from the trigger to sample 0
                [D(INPUTS)] ushort[,,]?          count;      // samples
                [D(INPUTS)] uint[,,]?            lanes;      // ways in bits 0..2, then 3 bits each: the block of way 0, 1 ...
                [D(INPUTS)] Binary[,,]?          start;      // place of sample 0 in the sequence of its blocks
                [D(INPUTS)] Binary[,,]?          gain;       // Gain

                // one entry for each block
                [D(CONVERTERS)] Binary[,,]?      converter;  // 0 - ADC1
                [D(CONVERTERS)] Binary[,,]?      width;      // inputs in its sequence
                [D(CONVERTERS)] ushort[,,]?      values;     // values in the block

                [D(MAX_PACKED)] Binary[,,]?      packed;     // the blocks one after another, each from a new byte
                [D(CAPTURE_SAMPLES)] ushort[,,]? fine;       // or, finer than a code, the blocks one after another

                ushort                           logic_pins;   // digital inputs in it: bit n - PBn, 0 - none
                uint                             logic_period; // ticks from a digital sample to the next
                longJS                           logic_first;  // ticks from the trigger to digital sample 0
                [D(CAPTURE_SAMPLES)] ushort[,,]? logic;        // bit n is PBn; the bits not in logic_pins mean nothing
            }

            /// The stream started or changed: all the Samples after this pack are taken with it.
            public class StreamScale
            {
                BasicAcquire    acquire;
                Overclock  overclock;
                uint       tick_hz;
                float      rate_hz;   // instants per second, as made; 0 - the stream ended
                [MinMax(0, 524_287)] uint inputs;    // bit mask of Input: what an instant holds
                ushort     logic;     // with no analog input: the digital pins of an instant, else 0
                [D(INPUTS)] Binary[,,]? gain;   // of each input of `inputs`, in the order of Input
                [D(INPUTS)] uint[,,]?   offset; // ticks from the instant to the sample of each
                [D(INPUTS)] Binary[,,]? converter; // of each: 0 - ADC1, for its correction
                StreamBits bits;      // whole codes; 8 bits: the upper 8 of the 12-bit code
            }

            /**
                Samples of the stream; the header StreamPosition says where they are in it: an instant is a value of each
                input, in the order of Input. B12: the values two in three bytes, one after another across instants; a
                pack holds an even number of values. With no analog input on the stream is digital and comes as Logic; in a
                file a client saves its instants are kept as Samples, two bytes each, PB0 .. PB15, and in a recording of
                the gateway as the Logic packs that came.
            */
            public class Samples
            {
                [D(MAX_CHUNK)] Binary[,,] data;
            }

            /**
                Instants of the digital stream, the lines of StreamScale.logic; the header StreamPosition says the number
                of the first one. Packed: every instant is the lines taken, a bit each, the lowest PB first, the instants
                one after another, the lowest bit of a byte first. Edges: from the lines at the first instant, `edges`
                records in time, one for every line that toggles: the number of the line among the taken ones ( as many
                bits as their count needs ), then the instants since the record before ( since the first instant for the
                first ) as an exp-Golomb code of `order`: n zeros, a one, n bits of (gap >> order) + 1 below its highest,
                then the `order` low bits of the gap.
            */
            public class Logic
            {
                LogicCode code;
                ushort    instants;
                ushort    lines;     // PB0 .. PB15 at the first instant
                ushort    edges;     // records of Edges
                [MinMax(0, 15)] byte order;
                [D(MAX_CHUNK)] Binary[,,] data;
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    FlashFailed,   // the calibration was not written
                    Busy,
                    BadWaveTable,  // the arbitrary waveform is too short
                    NoInstrument,  // the gateway holds no instrument: only its recordings
                    NoSuchRecording, // the gateway has no recording of that name
                }
            }

            /// Restart into the bootloader of the chip ( USB DFU ), to take a new firmware.
            public class Bootloader { }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>
                    <see cref = 'InCS'/>
                */
        struct ZT703S : Host
        {
            /// The most samples of one channel in one Samples pack.
            const int MAX_SAMPLES = 1024;

            /// The most bytes of the screen image in one ScreenImage pack.
            const int IMAGE_CHUNK = 1024;

            /// The most points of one period of the arbitrary waveform of the generator.
            const int ARBITRARY_POINTS = 1024;

            /// The longest name of a file of the instrument, in characters.
            const int MAX_FILE_NAME = 64;

            /// The most captures listed in one Captures pack.
            const int MAX_CAPTURES = 8;

            /// The most bytes of a capture file in one CaptureData pack.
            const int FILE_CHUNK = 1024;

            /// The TCP port the Gateway listens on by default.
            const int GATEWAY_PORT = 8530;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most bytes of the capture a Pointing carries.
            const int MAX_POINTING_BYTES = 1024 * 1024;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            public enum Model
            {
                ZT703S, ZT706S,
            }

            public enum Mcu
            {
                STM32H7B0, GD32H737,
            }

            /// The screen the instrument shows; the MODE key.
            public enum InstrumentMode
            {
                Oscilloscope, Multimeter, Generator,
            }

            public enum ChannelId
            {
                Ch1, Ch2,
            }

            /// Vertical scale. The probe factor multiplies it.
            public enum VoltsDiv
            {
                mV20, mV40, mV50, mV100, mV200, mV500, V1, V2, V2_5, V5, V10,
            }

            /// Horizontal scale.
            public enum TimeDiv
            {
                ns10, ns25, ns50, ns100, ns250, ns500, us1, us2, us5, us10, us20, us50, us100, us200, us500, ms1, ms2, ms5, ms10, ms20, ms50, ms100, ms200, ms500, s1, s2, s5, s10, s20,
            }

            public enum RecordLength
            {
                k64, k128, k256, k512,
            }

            public enum TriggerType
            {
                Edge, Width, Runt, Transition, Video,
            }

            /// What a Width, Runt or Transition trigger asks of the time, against min_ns and max_ns.
            public enum TriggerCondition
            {
                Any, Less, Greater, Inside, Outside,
            }

            public enum VideoStandard
            {
                PAL, NTSC,
            }

            public enum VideoEvent
            {
                AnyField, Field1, Field2, AnyLine, Line,
            }

            /// The function of the multimeter.
            public enum MeterFunction
            {
                VoltageDc, VoltageAc, Resistance, Continuity, Diode, Capacitance, CurrentDc, CurrentAc, MillivoltsDc, MillivoltsAc, MilliampsDc, MilliampsAc, Temperature, CurrentLoop, Unknown,
            }

            /// The physical quantity of a reading; its value is in the SI unit of it ( V, A, ohm, F, Hz, degree Celsius ).
            public enum Quantity
            {
                Unknown, Voltage, Current, Resistance, Capacitance, Frequency, Temperature,
            }

            /// State of a reading or of an operation.
            public enum Status
            {
                Ok, NoData, Busy, InvalidArgument, Unsupported, InvalidPacket, Overload, Stale, IoError, Timeout, Overflow, HardwareError, Uncalibrated, NoSpace, NoReading,
            }

            public enum RangeMode
            {
                Unknown, Auto, Manual,
            }

            public enum Thermocouple
            {
                B, E, J, K, N, R, S, T,
            }

            /// Where the temperature of the cold junction of the thermocouple comes from.
            public enum JunctionSource
            {
                Manual, McuStartup, McuLive,
            }

            public enum Shape
            {
                Sine, Square, Triangle, HalfSine, PositiveSine, Sawtooth, Arbitrary,
            }

            /// Output level profile of the ZT703S generator.
            public enum OutputLevel
            {
                Dedicated, Low, High, Custom,
            }

            /// How a square of the Dedicated level leaves the ZT703S.
            public enum SquareDrive
            {
                Factory, Pwm,
            }

            public enum SweepMode
            {
                Continuous, Linear, Log, Burst,
            }

            public enum SweepDirection
            {
                Up, Down, UpDown,
            }

            public enum OutputFault
            {
                Ok, Underrun, Transfer, Limit,
            }

            /// How much the counter trusts its reading.
            public enum CounterQuality
            {
                Clean, Filtered, Unverified, Uncertain, Changing,
            }

            /// A key of the front panel.
            public enum Key
            {
                F1, F2, F3, F4, Menu, Up, Down, Left, Right, Mode, HoldSave, AutoRange, Relative,
            }

            /// The command a Result answers.
            public enum Command
            {
                Run, Stop, Single, Force, AutoSetup, PressKey, ReadScreen, Mode, ResetStatistics, Channel, Horizontal, Trigger, MeterSettings, Generator, ArbitraryTable, Subscription, Logic,
                Panel, ZeroScope, SaveCapture, ListCaptures, ReadCapture, DeleteCapture,
            }

            public enum Outcome
            {
                Done,
                Refused,     // not possible now: held, busy with another action, a calibration, shutdown
                Unsupported, // this instrument or this build has no such function
                OutOfRange,  // a value outside its limits
            }

            /// How long without a key before the backlight goes down.
            public enum BacklightOff
            {
                Never, s30, min1, min2, min5, min10, min30,
            }

            /// The backlight while idle, percent; Dark: off.
            public enum IdleLevel
            {
                Dark, p5, p10, p15, p20, p25,
            }

            /// The instrument switches itself off after this long without use.
            public enum PowerOff
            {
                Never, min15, min30, min60,
            }

            /// What besides a key counts as use of the instrument.
            public enum Wake
            {
                Keys, Meter, Scope, Both,
            }

            /// The zero of the scope: the factory's, or the user's correction by numbers or by the offset DAC.
            public enum Zero
            {
                Factory, Software, Hardware,
            }

            /// How a zeroing of the scope goes, or went.
            public enum ZeroResult
            {
                None, Running, Complete, Cancelled, InputNotQuiet, Uncalibrated, Timeout, IoError, HardwareError, RestoreFailed, Shadowed,
            }

            /// A line of values in a recording: a channel, the readings of one quantity of the multimeter, a counter.
            public enum Track
            {
                Ch1, Ch2, Voltage, Current, Resistance, Capacitance, Frequency, Temperature, Counter1, Counter2,
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once: the capture, the meter, the
                settings groups, the supply. A new connection is subscribed to nothing; replies come without it.
            */
            public class Subscription
            {
                bool? frames;       // Capture and Samples of every new capture
                bool? meter;        // MeterReading, each new one
                bool? counter;      // CounterReading of the channels that are on
                bool? settings;     // a settings group, when it changes
                bool? health;       // Health, when it changes
                uint? first_sample; // of the window of the record that Samples carry
                uint? max_samples;  // of the window, per channel; 0 - to the end of the record
            }

            /// Vertical settings of one channel. The channel field says which; the others are the changes.
            public class Channel
            {
                ChannelId              channel;
                bool?                  enabled;
                VoltsDiv?              volts_div;
                [MinMax(0, 160)] byte? position;          // of the channel's 0 V, in lines of the grid, 80 - the centre
                CouplingDcAc?              coupling;
                ushort?                probe_numerator;   // 1, 10, 20, 50, 100, 200, 500, 1000 or 10000
                ushort?                probe_denominator;
            }

            /// Time base and record.
            public class Horizontal
            {
                TimeDiv?      time_div;
                RecordLength? record_length;
                bool?         roll_auto;     // roll the trace at slow time bases
                bool?         longer_record; // trade sample rate for a longer record
                bool?         interleave;    // both ADCs on CH1 ( ZT703S )
            }

            public class Trigger
            {
                ChannelId?                  channel;
                Edge?                       edge;
                BasicTriggerMode?                mode;
                [MinMax(-128, 127)] short?  level;       // in codes of the channel
                [MinMax(0, 1000)] ushort?   position;    // of the trigger point in the record, thousandths
                bool?                       reject;      // noise reject
                TriggerType?                tYpe;
                TriggerCondition?           condition;
                [MinMax(-128, 127)] short?  level2;      // the second level of Runt and Transition
                uint?                       min_ns;
                uint?                       max_ns;
                VideoStandard?              video_standard;
                VideoEvent?                 video_event;
                [MinMax(1, 625)] ushort?    video_line;
            }

            /// The screen shown and whether the scope, the meter and the generator run together.
            public class Mode
            {
                InstrumentMode? screen;
                bool?           parallel;
            }

            /**
                Which channels are logic lines. The level of a logic line is taken from the samples of the channel: high
                above the threshold, low below it, with a few codes of hysteresis. The threshold is in codes of the
                channel, as Trigger.level. A channel that is off stays off.
            */
            public class Logic
            {
                bool?                      ch1; // CH1 is a logic line: its Samples are bits
                bool?                      ch2;
                [MinMax(-128, 127)] short? threshold1; // of CH1
                [MinMax(-128, 127)] short? threshold2; // of CH2
            }

            /**
                The screen and the power settings of the instrument. Send only the fields to change. A value of an older
                settings file that the menu no longer offers is absent.
            */
            public class Panel
            {
                [MinMax(10, 100)] byte? brightness; // backlight, percent
                BacklightOff?           backlight_off;
                IdleLevel?              idle_level;
                PowerOff?               power_off;
                Wake?                   wake;
            }

            public class MeterSettings
            {
                MeterFunction?              meter_function;
                bool?                       auto_range;
                [MinMax(0, 31)] byte?       range_index;     // a fixed range, ends auto_range
                bool?                       hold;
                bool?                       relative;
                Thermocouple?               thermocouple;
                JunctionSource?             junction_source;
                [MinMax(-500, 1000)] short? junction_deci_c; // of JunctionSource.Manual, 0.1 degree Celsius
                bool?                       fahrenheit;
            }

            /**
                The signal generator. ZT703S: the level profile and codes set the amplitude; ZT706S: amplitude_mv.
                The sweep and burst fields matter when sweep_mode is not Continuous.
            */
            public class Generator
            {
                bool?                        enabled;
                bool?                        restore_at_start; // the last output is restored at power-on
                Shape?                       shape;
                OutputLevel?                 level;
                SquareDrive?                 square_drive;
                MilliHertz?                  frequency_millihertz;
                [MinMax(0, 4095)] ushort?    minimum_code;
                [MinMax(0, 4095)] ushort?    maximum_code;
                [MinMax(0, 1000)] ushort?    duty_permille;
                [MinMax(0, 5000)] ushort?    amplitude_mv;
                uint?                        arbitrary_rate_hz; // samples per second of the arbitrary waveform
                SweepMode?                   sweep_mode;
                SweepDirection?              sweep_direction;
                byte?                        low_step;          // first frequency of the sweep, index in the instrument's list
                byte?                        high_step;
                [MinMax(1, 6000)] ushort?    time_tenths;       // of one sweep, 0.1 s
                byte?                        cycles;            // of a burst
                byte?                        idle;              // of a burst
                [MinMax(1000, 2600)] ushort? dac_scale_mv;
            }

            /**
                Which instrument answers. Reply to GetState. Each console is made for this instrument and knows what
                never changes; here is only what differs between its models, boards and builds.
            */
            public class Info
            {
                Model  model;
                Mcu    mcu;
                [D(+32)] string version;       // of the firmware
                [D(+32)] string serial;
                uint   max_record_points;
                bool   generator_levels;       // the amplitude is set by level profile and codes, not in millivolts
                bool   square_only;            // the jack plays the PWM square alone
                ushort arbitrary_min_points;
                ushort arbitrary_max_points;
                bool   interleave;
            }

            /// Run state of the capture. Reply to GetState; sent as it changes to a subscriber of the settings.
            public class State
            {
                bool running;
                bool held;
                bool waiting;   // for a trigger
                bool triggered; // the last capture has its trigger
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                [MinMax(0, 65535)] ushort battery_mv; // an estimate
                [MinMax(0, 100)] byte     battery_percent;
                bool                      external_power;
                bool                      full;
                bool                      low;
            }

            /// Scale of one channel of a Capture.
            public class ChannelScale
            {
                float                 volts_per_code;
                float                 zero_code;
                ushort                millivolts_per_div;
                ushort                probe_numerator;
                ushort                probe_denominator;
                CouplingDcAc              coupling;
                [MinMax(0, 160)] byte position;
                bool                  calibrated; // false: volts_per_code and zero_code are nominal
                short?                threshold;  // present: a logic line, its Samples are bits taken with this threshold
            }

            /// One capture: what it was taken with. The Samples of the channels that are on follow it.
            public class Capture
            {
                uint          sample_rate_numerator;   // samples per second of each channel
                uint          sample_rate_denominator;
                Nanoseconds   time_div_ns;             // 0: the whole record on the screen
                uint          samples;                 // of each channel in the record
                uint          first_sample;            // of the window that Samples carry
                uint          sample_count;            // of the window
                uint          trigger_index;           // in the record
                int           trigger_shift;           // the trigger is that far from its configured place
                int           event_offset;            // of the comparator event from trigger_index
                bool          triggered;
                bool          rolling;
                bool          forced;
                ChannelScale? ch1;                     // absent: the channel is off
                ChannelScale? ch2;
            }

            /// A part of one channel of a Capture ( SamplesPosition ).
            public class Samples
            {
                // Signed codes, two's complement. Of a logic line: bits, bit i of codes[k] is the point
                // first_index + 8k + i; the spare bits of the last byte are 0.
                [D(MAX_SAMPLES)] Binary[,,] codes;
            }

            /// One reading of the multimeter.
            public class MeterReading
            {
                uint          sequence;
                MeterFunction meter_function;
                Quantity      quantity;
                Status        status;
                RangeMode     range_mode;
                float?        value;              // in the SI unit of quantity; absent: no number ( open, overload )
                Quantity?     secondary_quantity;
                float?        secondary_value;
                bool          hold;
                bool          relative;
                bool          true_rms;
                byte          decimals;           // of the meter's own text; 255 unknown
                [D(+15)] string text;             // the reading as the meter shows it
                [D(+11)] string unit;
                [D(+19)] string secondary_text;
            }

            /// Frequency of the signal of one channel as the hardware counter measures it.
            public class CounterReading
            {
                ChannelId      channel;
                Frequency?     hertz;    // absent: no signal
                uint           edges;
                uint           gate_us;
                CounterQuality quality;
            }

            /// What the generator does now. Reply to GetState; sent as it changes to a subscriber of the settings.
            public class Output
            {
                bool        running;
                Status      status;
                OutputFault fault;
                uint        faults;           // since power-on
                ushort      arbitrary_points; // of the loaded arbitrary waveform; 0 - none
            }

            /// A part of the screen as a BMP file ( ImagePosition ). Reply to ReadScreen.
            public class ScreenImage
            {
                [D(IMAGE_CHUNK)] Binary[,,] bytes;
            }

            /// The zero of the scope. Reply to GetState; sent as it changes to a subscriber of the settings.
            public class Zeroing
            {
                Zero                   in_force;
                ZeroResult             result;   // of the zeroing last asked for
                [MinMax(0, 100)] byte  percent;  // of the one running
            }

            /// A capture file of the instrument, /openosc/CAPTURES.
            public class CaptureEntry
            {
                [D(+MAX_FILE_NAME)] string name;
                uint                       bytes;
                uint                       written; // FAT date << 16 | FAT time, the instrument's wall clock; 0 - unknown
            }

            /**
                Reply to ListCaptures: the captures from the `skip`-th on, at most MAX_CAPTURES of them, of `total`, in
                the order of the drive.
            */
            public class Captures
            {
                uint                               free_bytes; // on the drive
                ushort                             skip;
                ushort                             total;
                [D(MAX_CAPTURES)] CaptureEntry[,,] files;
            }

            /// A part of a capture file as it is on the drive ( CapturePosition ). Reply to ReadCapture.
            public class CaptureData
            {
                [D(FILE_CHUNK)] Binary[,,] bytes;
            }

            /// The answer to a command, and to a setting that was refused.
            public class Result
            {
                Command command;
                Outcome outcome;
            }

            /**
                Why an earlier run of the firmware ended before its own restart, from the record it left in RAM. Sent
                after Info when this run started with one. pc and lr are addresses in the image of Info.version ( the
                map of that build names the place ); cfsr and hfsr are the Cortex-M fault status registers.
            */
            public class Crash
            {
                Cause cause;
                Image image;
                uint  pc;
                uint  lr;
                uint  cfsr;
                uint  hfsr;
                /// Fault: 1 - the stacked frame was unreadable. Interrupt: the vector. Stall: ms without progress.
                /// InitFailure: the error. StackOverflow: the words of the stack left.
                uint  detail;

                enum Cause { Fault, Interrupt, InitFailure, Stall, StackOverflow }
                enum Image { Recovery, Application }
            }

            /**
                The settings of the instrument as the firmware keeps them in a file ( connection Stored ). Indices of
                the firmware's own enumerations: its sources name them, the firmware checks every value on reading.
            */
            public class SavedSettings
            {
                Display  display;
                Power    power;
                Probe    ch1;
                Probe    ch2;
                Times    trigger_times;
                Trigger  trigger;
                Capture  capture;
                Keys     keys;
                Bode     bode;
                Output   generator;
                Codes    generator_codes;
                Program  generator_program;
                ulong    timebase_ns;
                ulong    generator_millihertz;
                [D(8)]  uint[]   readouts;        // two channels of four
                byte             scheme;
                [D(14)] uint[]   scope_colors;    // index | r << 8 | g << 16 | b << 24
                Decode           decode;
                Levels           decode_levels;
                Noise            decode_noise;
                Uart             uart;
                Spi              spi;
                uint             spi_manual_start;
                Can              can;
                int              can_difference_mv;
                Lines            lines;
                Wires            wires;
                [D(32)] Binary[] lin_lengths;     // a nibble per identifier
                Meter            meter;
                [D(21)] ulong[]  meter_roles;     // color | font << 8 | style << 16 | r << 24 | g << 32 | b << 40
                LogWarn          log_warn;
                Hold             hold;
                Holding          holding;
                Temperature      temperature;
                Loop             current_loop;
                [D(+71)] string? awg_file;

                class Display
                {
                    [MinMax(0, 127)] byte brightness;
                    [MinMax(0, 3)] byte   theme;
                    [MinMax(-64, 63)] sbyte utc_quarters;
                    [MinMax(0, 3)] byte   show_fps;
                    byte                  tooltips_hidden;
                    [MinMax(0, 3)] byte   battery_display;
                    byte                  battery_color;
                    bool                  pan_reverse;
                    bool                  clock_indicator;
                    [MinMax(0, 3)] byte   hold_time;
                    bool                  menu_left_step;
                    [MinMax(0, 7)] byte   menu_contrast;
                    [MinMax(0, 63)] byte  language;
                    bool                  swap_channels;
                    [MinMax(0, 3)] byte   instrument_mode;
                    bool                  legacy_identity;
                    bool                  meter_remember_function;
                    bool                  scope_popups;
                    bool                  meter_popups;
                }
                class Power
                {
                    sbyte                 battery_gain_permille;
                    short                 battery_offset_mv;
                    [MinMax(0, 3)] byte   usb_controller;
                    [MinMax(0, 15)] byte  companion;
                    ushort                backlight_s;
                    [MinMax(0, 127)] byte dim_percent;
                    [MinMax(0, 3)] byte   wake;
                    byte                  power_off_minutes;
                }
                class Probe // one channel of the scope
                {
                    bool   enabled;
                    bool   coupling;
                    byte   position;
                    ushort millivolts;
                    ushort numerator;
                    ushort denominator;
                }
                class Times
                {
                    uint minimum_ns;
                    uint maximum_ns;
                }
                class Trigger
                {
                    [MinMax(0, 1023)] ushort position;
                    sbyte                    level;
                    sbyte                    level2;
                    bool                     source;
                    bool                     edge;
                    [MinMax(0, 3)] byte      mode;
                    bool                     reject;
                    [MinMax(0, 7)] byte      kind;
                    [MinMax(0, 7)] byte      condition;
                    [MinMax(0, 1023)] ushort video_line;
                    [MinMax(0, 15)] byte     video;
                }
                class Capture
                {
                    uint                record_points;
                    [MinMax(0, 7)] byte run_mode;
                    [MinMax(0, 3)] byte roll_auto;
                    [MinMax(0, 3)] byte longer_record;
                    [MinMax(0, 3)] byte interleave;
                    byte                factory_record_format;
                    bool                short_window_counter;
                    bool                record_basis;
                    byte                arrangement;
                }
                class Keys
                {
                    bool                 classic_auto;
                    [MinMax(0, 15)] byte f1_hold;
                    [MinMax(0, 15)] byte f2_hold;
                    [MinMax(0, 15)] byte f3_hold;
                    [MinMax(0, 15)] byte f4_hold;
                    bool                 keep_zoom;
                    bool                 invert_scale;
                    bool                 keep_offset;
                    bool                 channel_menu_cycle;
                    bool                 all_scale_steps;
                }
                class Bode
                {
                    byte                     start;
                    byte                     stop;
                    [MinMax(0, 3)] byte      density;
                    [MinMax(0, 7)] byte      settle;
                    [MinMax(0, 3)] byte      averages;
                    [MinMax(0, 7)] byte      drive;
                    [MinMax(0, 4095)] ushort low;
                    [MinMax(0, 4095)] ushort high;
                }
                class Output // of the generator
                {
                    [MinMax(0, 7)] byte      shape;
                    [MinMax(0, 3)] byte      level;
                    bool                     square_drive;
                    bool                     startup;
                    bool                     last_output;
                    bool                     reference;
                    [MinMax(0, 1023)] ushort duty_permille;
                    [MinMax(0, 8191)] ushort amplitude_mv;
                    [MinMax(0, 4095)] ushort full_scale_mv;
                    byte                     arrangement;
                }
                class Codes
                {
                    [MinMax(0, 4095)] ushort minimum;
                    [MinMax(0, 4095)] ushort maximum;
                    uint                     arbitrary_rate;
                }
                class Program // sweep and burst
                {
                    [MinMax(0, 3)] byte mode;
                    [MinMax(0, 3)] byte direction;
                    byte                low;
                    byte                high;
                    ushort              tenths;
                    byte                cycles;
                    byte                idle;
                }
                class Decode
                {
                    bool                 enabled;
                    [MinMax(0, 31)] byte protocol;
                    [MinMax(0, 3)] byte  view;
                    bool                 live;
                    bool                 channel;
                    bool                 manual_hysteresis;
                    bool                 sbus_normal;
                    bool                 dshot_bidirectional;
                    bool                 dcf77_inverted;
                    byte                 dcf77_carrier;
                    bool                 sdi12_normal;
                    byte                 smbus_pec;
                    byte                 swd_turnaround;
                    byte                 swd_data_phase;
                    ushort               crsf_baud_units;
                }
                class Levels
                {
                    int ch1_mv;
                    int ch2_mv;
                }
                class Noise
                {
                    uint hysteresis_mv;
                    uint min_pulse_ns;
                }
                class Uart
                {
                    uint                 baud;
                    [MinMax(0, 15)] byte data_bits;
                    [MinMax(0, 3)] byte  parity;
                    [MinMax(0, 7)] byte  stop_half_bits;
                    bool                 msb_first;
                    bool                 inverted;
                    [MinMax(0, 3)] byte  ascii;
                    short                rs232_threshold_mv;
                }
                class Spi
                {
                    bool                 clock_channel;
                    [MinMax(0, 3)] byte  mode;
                    [MinMax(0, 63)] byte bits;
                    bool                 msb_first;
                    bool                 manual;
                    uint                 gap_ns;
                }
                class Can
                {
                    [MinMax(0, 1048575)] uint  bitrate;
                    [MinMax(0, 16777215)] uint data_bitrate;
                    [MinMax(0, 1023)] ushort   sample_point;
                    [MinMax(0, 1023)] ushort   data_sample_point;
                }
                class Lines
                {
                    int  rs485_threshold_mv;
                    uint lin_baud;
                }
                class Wires
                {
                    [MinMax(0, 3)] byte can_source;
                    bool                rs485_source;
                    bool                rs485_inverted;
                    bool                i2c_sda_channel;
                    bool                lin_enhanced;
                }
                class Meter
                {
                    [MinMax(0, 3)] byte  display;
                    bool                 statistics;
                    bool                 automatic;
                    [MinMax(0, 7)] byte  range_index;
                    bool                 bar;
                    bool                 diode_tones;
                    [MinMax(0, 7)] byte  f2_priority;
                    bool                 f4_temperature;
                    bool                 f4_current_loop;
                    [MinMax(0, 3)] byte  face;
                    [MinMax(0, 3)] byte  palette;
                    [MinMax(0, 15)] byte range_function;
                    bool                 preset;
                    bool                 bar_unit;
                    bool                 large_reading;
                    [MinMax(0, 15)] byte trend_span;
                    byte                 digital_arrangement;
                    byte                 analog_arrangement;
                    [MinMax(0, 15)] byte meter_function;
                }
                class LogWarn
                {
                    bool                 log_events;
                    [MinMax(0, 15)] byte log_interval;
                    [MinMax(0, 15)] byte log_duration;
                    [MinMax(0, 15)] byte log_band;
                    bool                 warning;
                    byte                 warning_dc_volts;
                    byte                 warning_ac_volts;
                    byte                 warning_color;
                }
                class Hold
                {
                    [MinMax(0, 3)] byte mode;
                    ushort              delay_ms;
                    ushort              stable_ms;
                    ushort              band_digits;
                }
                class Holding
                {
                    ushort rearm_digits;
                    ushort min_readings;
                    ushort zero_digits;
                }
                class Temperature
                {
                    int                 junction_deci_c;
                    bool                fahrenheit;
                    [MinMax(0, 3)] byte source;
                    [MinMax(0, 7)] byte thermocouple;
                }
                class Loop
                {
                    [MinMax(-1048576, 1048575)] int low_tenths;
                    [MinMax(-1048576, 1048575)] int high_tenths;
                    [MinMax(0, 7)] byte             unit;
                    byte                            flags;
                }
            }

            /**
                The settings that came later ( OpenOSC 0.24.8 ), in the same file after SavedSettings: a file written
                before them has SavedSettings alone and still loads, these keep their defaults.
            */
            public class SavedSettingsMore
            {
                uint                 trigger_holdoff_us; // 0: off
                [MinMax(0, 3)] byte  probe_kinds;        // bit 0 CH1, bit 1 CH2: a current probe
                byte                 beeper_pitch;       // hundreds of hertz, 0: the default
                byte                 beeper_duty;        // percent, 0: the default
                [MinMax(0, 3)] byte  meter_tube;         // the digits past the face of Meter: 0 none, 1 Panaplex, 2 Nixie
                [MinMax(0, 15)] byte clamp;              // the current clamp on the V jack, 0: off
                [MinMax(0, 15)] byte dbm_preset;         // the dBm reference: a preset, or the user's own ohms
                ushort               dbm_custom;
                [MinMax(0, 7)] byte  temperature_sensor; // 0 thermocouple, else a platinum RTD
                byte                 lead_centi_ohm;
                sbyte                offset_deci_c;
            }

            /// Limits of the parts check, a set per meter function.
            public class SavedQc
            {
                [D(14)] Check[]  checks;
                [D(42)] double[] values; // nominal, low, high of each check

                class Check
                {
                    bool                 beep;
                    bool                 directional;
                    bool                 limits;
                    bool                 cpk_on_screen;
                    [MinMax(0, 15)] byte window;
                    ushort               tolerance_permille;
                    bool                 nominal_set;
                    bool                 low_set;
                    bool                 high_set;
                }
            }

            /// The custom theme of the screen and the waveform options it remembers.
            public class SavedTheme
            {
                [MinMax(0, 3)] byte layout;
                [D(12)] uint[]      colors;         // background, foreground, accent, grid, channel1, channel2, panel, muted, generator, math, reference, cursor
                [D(27)] Element[]   elements;       // nine of each screen: scope, multimeter, generator
                [D(27)] uint[]      element_colors;
                [D(+63)] string?    scope_icon;
                [D(+63)] string?    meter_icon;
                [D(+63)] string?    generator_icon;
                View                view;
                Zoom                zoom;
                Extra               extra;
                Trace               ch1;
                Trace               ch2;
                Look                ch1_look;
                Look                ch2_look;
                Cursors             cursors;
                Counter             counter;
                MathTrace           math_trace;

                class Element
                {
                    [MinMax(0, 511)] ushort x;
                    [MinMax(0, 511)] ushort y;
                    [MinMax(0, 511)] ushort width;
                    [MinMax(0, 511)] ushort height;
                    byte                    font;
                    bool                    visible;
                    [MinMax(0, 15)] byte    z;
                }
                class View
                {
                    [MinMax(0, 7)] byte  mode;
                    [MinMax(0, 3)] byte  style;
                    [MinMax(0, 3)] byte  grid;
                    [MinMax(0, 15)] byte math;
                    [MinMax(0, 3)] byte  reduction;
                    [MinMax(0, 3)] byte  interpolation;
                    [MinMax(0, 3)] byte  delay_label;
                    byte                 math_input;
                    byte                 math_filter;
                    byte                 eye0;
                    byte                 eye1;
                    byte                 eye2;
                }
                class Zoom
                {
                    ushort                zoom;
                    ushort                persistence_ms;
                    byte                  averaging;
                    byte                  zoom_out;
                    [MinMax(0, 127)] byte grid_brightness;
                    bool                  lock_trigger;
                    bool                  show_trigger;
                    bool                  show_zero;
                    bool                  glow;
                    bool                  peak_hold;
                    bool                  show_scale;
                    bool                  generator_details;
                    bool                  trigger_lines_on_focus;
                }
                class Extra
                {
                    int                 pan_ppb;
                    bool                square_grid;
                    [MinMax(0, 3)] byte window;
                    [MinMax(0, 3)] byte scale;
                    bool                channel;
                    bool                remove_dc;
                    bool                full_rate;
                    bool                thd;
                    [MinMax(0, 3)] byte distortion;
                    byte                averages;
                }
                class Trace
                {
                    short  position_permille;
                    ushort gain_percent;
                }
                class Look
                {
                    [MinMax(0, 15)] byte  width;
                    byte                  opacity;
                    bool                  visible;
                    bool                  invert;
                    [MinMax(0, 7)] byte   grade;
                    byte                  grade_color;
                    [MinMax(0, 127)] byte brightness;
                    [MinMax(0, 7)] byte   density_duration;
                }
                class Cursors
                {
                    [MinMax(0, 1023)] ushort x_a;
                    [MinMax(0, 1023)] ushort x_b;
                    [MinMax(0, 1023)] ushort y_a;
                    [MinMax(0, 1023)] ushort y_b;
                    bool                     channel;
                    bool                     time;
                    bool                     voltage;
                    bool                     paired;
                }
                class Counter
                {
                    [MinMax(0, 3)] byte         source;
                    byte                        average;
                    [MinMax(-1024, 1023)] short ppm;
                    bool                        estimate;
                    bool                        timed;
                    [MinMax(0, 7)] byte         decimals;
                }
                class MathTrace
                {
                    short  position_permille;
                    ushort gain_percent;
                    bool   remove_dc;
                    byte   scale_step;
                }
            }

            /// The theme's channel filters ( OpenOSC 0.24.8 ), in the same file after SavedTheme.
            public class SavedThemeMore
            {
                [D(7)] Binary[] channel_filters; // two channels of kind and cutoff in three bytes each, then "details off"
            }

            /// The user's zero correction of the scope, over the factory calibration named by factory_crc.
            public class SavedZero
            {
                ushort          factory_crc;
                bool            enabled;
                [D(154)] float[] codes; // two channels, eleven ranges, seven positions
            }

            /// The user's correction of the gain of each range.
            public class SavedGain
            {
                ushort          factory_crc;
                bool            enabled;
                [D(22)] float[] gain; // two channels, eleven ranges
            }

            /// The user's zero correction by the offset DAC.
            public class SavedPwm
            {
                ushort            factory_crc;
                bool              enabled;
                [D(154)] ushort[] compare; // two channels, eleven ranges, seven positions
            }

            /// The offset between the two ADCs interleaved on one channel.
            public class SavedInterleave
            {
                ushort          factory_crc;
                bool            enabled;
                float           offset;
                [D(8)] Clock[]  clocks;
                byte            count;

                class Clock
                {
                    ushort core_mhz;
                    byte   adc_divider;
                    float  offset;
                }
            }

            /// The filters that match the two ADCs, one per measured setting.
            public class SavedMatch
            {
                ushort             factory_crc;
                [D(3)] uint[]      serial;
                byte               count;
                [D(4)] Front[]     fronts;
                [D(8)] uint[]      rates; // numerator, denominator of each
                [D(36)] short[]    taps;  // nine of each, Q15

                class Front
                {
                    ushort clock_mhz;
                    ushort range_mv;
                    short  position;
                    bool   ac;
                }
            }

            /// What a start of the guarded run mode leaves: an unconfirmed start forces the default profile.
            public class SavedGuard
            {
                byte profile;
                byte state;   // 0 starting, 1 ok, 2 stopped
            }

            /// Capture continuously.
            public class Run { }

            /// Take one capture and stop.
            public class Single { }

            /// Choose the scales and the trigger that fit the signals.
            public class AutoSetup { }

            /// Press a key of the front panel, for the functions that live in its menus.
            public class PressKey
            {
                Key                          key;
                [MinMax(30, 10000)] ushort   hold_ms;
            }

            /// One period of the arbitrary waveform: DAC codes 0..4095. Selects nothing: set Generator.shape.
            public class ArbitraryTable
            {
                [D(ARBITRARY_POINTS)] ushort[,,] points;
            }

            /// Zero the scope with the input shorted, Software or Hardware. Zeroing tells how it goes.
            public class ZeroScope
            {
                Zero zero;
            }

            /// Give up the zeroing that runs: the old calibration stays.
            public class CancelZero { }

            /// Ask for the capture files, from the `skip`-th on.
            public class ListCaptures
            {
                ushort skip;
            }

            /// Ask for one capture file.
            public class ReadCapture
            {
                [D(+MAX_FILE_NAME)] string name;
            }

            /// Delete one capture file.
            public class DeleteCapture
            {
                [D(+MAX_FILE_NAME)] string name;
            }
        }

        /**
                    <see cref = 'InC'/>--
                    <see cref = 'DSO5012H.Samples'/>
                    <see cref = 'InC'/>
                */
        struct DSO5012H : Host
        {
            /// ADC code of 0 V with offset 0.
            const int ADC_ZERO = 128;

            /// The divider of the scale of Frame: uv_scale / CALIB_UNIT is millivolts per code.
            const int CALIB_UNIT = 1024;

            /// A logic line changes its level only this far past the threshold, in ADC codes.
            const int LOGIC_HYSTERESIS = 4;

            /// Samples of the capture memory.
            const int MEMORY_SAMPLES = 128 * 1024;

            /// The most bytes in one Samples pack.
            const int CHUNK_BYTES = 4096;

            /// Vertical pixels of the instrument's screen in one division: the unit of offsets and trigger levels.
            const int PIXELS_PER_DIV = 25;

            /// Vertical ranges of the front end: entries of the calibration tables.
            const int RANGES = 8;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The TCP port the Gateway listens on by default.
            const int NETWORK_PORT = 8512;

            /// The longest name of a recording of the gateway.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns of the view of a recording.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of the window of a recording that travels as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most bytes of the capture a Pointing carries.
            const int MAX_POINTING_BYTES = MEMORY_SAMPLES;

            /// Vertical scale of the input.
            public enum VoltsDiv
            {
                mV50, mV100, mV200, mV500, V1, V2, V5, V10,
            }

            /// Time base.
            public enum TimeDiv
            {
                ns50, ns100, ns200, ns500, us1, us2, us5, us10, us20, us50, us100, us200, us500, ms1, ms2, ms5, ms10, ms20, ms50, ms100, ms200, ms500,
            }

            /// The scale the samples of a Frame were taken with.
            public class Scale
            {
                VoltsDiv volts_div;
                CouplingDcAc coupling;
                uint     uv_scale;  // millivolts per code, times CALIB_UNIT ( the calibration of the range )
                int      offset_mv; // what the vertical position adds: subtract it
            }

            /// Time base. Send only the fields to change.
            public class Horizontal
            {
                TimeDiv?              time_div;
                [MinMax(-2000000000, 2000000000)] int? position_ns; // of the screen centre from the trigger
                [MinMax(0, 13)] byte? rate_limit;                   // the sample rate is at most 125 MS/s >> rate_limit
            }

            /// Input channel. Send only the fields to change.
            public class Vertical
            {
                VoltsDiv?                  volts_div;
                [MinMax(-250, 250)] short? offset_px; // of 0 V from the screen centre, PIXELS_PER_DIV to a division
                CouplingDcAc?                  coupling;
                bool?                      logic;     // the input is a logic line: its captures are bits, see Frame
                byte?                      threshold; // of the logic line: ADC code
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode?               mode;
                EdgeBoth?                      edge;
                [MinMax(-100, 100)] sbyte? level_px; // from the screen centre, PIXELS_PER_DIV to a division
                bool?                      running;  // acquisition runs; false holds the capture
            }

            /// The screen of the instrument. Send only the fields to change.
            public class Panel
            {
                [MinMax(0, 100)] byte? brightness;   // backlight, percent
                bool?                  measurements; // the instrument's own measurement line is shown
            }

            /**
                The calibration of this instrument, kept in its flash. Send only the fields to change. The defaults are
                those of the author of the firmware and do not fit another instrument.
            */
            public class Calibration
            {
                [MinMax(1900, 2200)] ushort?          dac_zero;      // DAC code that puts 0 V at ADC_ZERO
                [MinMax(-64, 64)] sbyte?              channel_delta; // added to the samples of the second ADC at 125 MS/s
                [D(RANGES), MinMax(0, 4000000)] uint[]? vs_mult;     // uv_scale of each VoltsDiv
                [D(RANGES), MinMax(0, 100000)] uint[]?  dac_mult;    // DAC codes per pixel of offset, times CALIB_UNIT, of each VoltsDiv
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once. A new connection is subscribed
                to nothing; replies come without it.
            */
            public class Subscription
            {
                bool?                                       frames;   // Frame and Samples of captures, as fast as the link takes them
                [MinMax(-131072, 131071)] int?              first;    // of the window: samples from the trigger
                [MinMax(1, MEMORY_SAMPLES)] uint?           count;    // of the window: samples
                [MinMax(1, 4096)] ushort?                   peak;     // 1: every sample; n: the lowest and the highest of each n samples
                bool?                                       settings; // Info and a settings group, when it changes
                bool?                                       health;   // Health, when it changes
            }

            /// Reply to GetState.
            public class Info
            {
                byte major; // firmware version
                byte minor;
                byte patch;
                bool calibration_mode; // the instrument was switched on in its calibration mode
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                ushort battery_mv;
                bool   charging;
            }

            /**
                A capture, or the window of it the Console asked for. Samples packs follow: `bytes` bytes in all. With
                peak above 1 they are pairs ( lowest, highest ) of blocks of peak samples. A Frame that comes before
                the data of the former one is complete replaces it ( a setting changed in between ).
            */
            public class Frame
            {
                Scale       vertical;
                uint        sample_period_ns;
                [MinMax(-131_072, 131_071)] int first;         // index of the first sample from the trigger sample, which is 0
                [MinMax(0, MEMORY_SAMPLES)] uint count;         // samples the data covers
                ushort      peak;          // 1: a byte per sample
                [MinMax(0, 1_000_000)] uint bytes;
                BasicTriggerMode trigger_mode;
                EdgeBoth        edge;
                byte        trigger_code;  // ADC code of the trigger level
                bool        triggered;     // false: Auto mode showed a capture without a trigger
                [MinMax(-131_072, 131_071)] int memory_first;  // the capture memory holds the samples memory_first ..
                [MinMax(-131_072, 131_071)] int memory_last;   // .. memory_last from the trigger: what ReadMemory can give
                uint        blind_us;      // microseconds the input was not recorded since the capture before: the memory held that one while it was sent

                /**
                    A logic line: the data is this many bits, the first in bit 0 of the first byte. With peak 1 a bit
                    is a sample; above 1 a block of peak samples is two bits, its lowest level and its highest.
                */
                [MinMax(1, MEMORY_SAMPLES)] uint? logic_samples;
            }

            /// Bytes of the data of a Frame; the header SampleIndex says where they are in it, counted in bytes.
            public class Samples
            {
                [D(CHUNK_BYTES)] Binary[,,] data;
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    NoCapture,    // there is no complete capture in the memory
                    Running,      // ReadMemory needs the acquisition stopped
                    Busy,         // a frame is on its way
                    NoSuchFile,   // told by the gateway: it has no recording of this name
                    DriveError,   // told by the gateway: it can not write the recording
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                }
            }

            /**
                Ask for a part of the capture in the memory of a stopped instrument: a Frame and its Samples come.
                The whole record is first = Frame.memory_first, count = MEMORY_SAMPLES.
            */
            public class ReadMemory
            {
                [MinMax(-131072, 131071)] int   first; // samples from the trigger
                [MinMax(1, MEMORY_SAMPLES)] uint count;
                [MinMax(1, 4096)] ushort         peak;
            }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'DSO510.Frame'/>
                    <see cref = 'DSO510.Samples'/>
                    <see cref = 'CaptureData'/>
                    <see cref = 'InC'/>
                */
        struct DSO510 : Host
        {
            /// Samples of the ADC in one vertical division of the screen.
            const int CODES_PER_DIV = 25;

            /// ADC code of 0 V with offset 0.
            const int ADC_CENTER = 128;

            /// The most samples in one Frame (four screens).
            const int MAX_FRAME = 4800;

            /// The most samples in one Samples pack of the stream.
            const int MAX_SAMPLES = 1024;

            /// Steps of `fine` in one ADC code.
            const int FINE_STEPS = 16;

            /// The TCP port of the instrument's own network module; the Gateway listens on it too by default.
            const int NETWORK_PORT = 8510;

            /// The most clients the instrument admits on its network.
            const int MAX_CLIENTS = 4;

            /// Bytes of an X25519 key.
            const int KEY_BYTES = 32;

            /// The largest firmware image, in bytes.
            const long MAX_FIRMWARE_BYTES = 65536 * 3;

            /// The largest page of the network port ( DSO510.WEB ), in bytes: the size of the drive. Less fits: what the drive
            /// has free, and a new page is written beside the old one.
            const long MAX_PAGE_BYTES = 5 * 1024 * 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// Offset calibration points of one end: 3 sets by 10 ranges.
            const int CAL_SIZE = 30;

            /// Points of one period of the Custom waveform of the generator.
            const int GEN_TABLE = 256;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// Horizontal scale.
            public enum TimeDiv
            {
                ns50, ns100, ns200, ns500, us1, us2, us5, us10, us20, us50, us100, us200, us500, ms1, ms2, ms5, ms10, ms20, ms50,
            }

            /**
                How much the instrument smooths the trace: the more, the less noise and the lower the bandwidth - a pulse shorter
                than the averaged stretch is flattened. Off: the readings of the ADC as they are.
            */
            public enum Smoothing
            {
                Off, Low, Medium, High,
            }

            /// Waveform of the signal generator.
            public enum Waveform
            {
                Sine, Square, Triangle, Sawtooth, DC, HalfWave, FullWave, ExpRise, ExpFall,
                Custom, // the shape of Generator.table
            }

            /// What the screen of the instrument shows in place of the trace.
            public enum ScreenView
            {
                Trace, Spectrum,
            }

            /// What the instrument measures on a capture.
            public enum Measurement
            {
                Frequency, Period, DutyPositive, DutyNegative, WidthPositive, WidthNegative, Max, Min, PeakToPeak, Amplitude, RMS, Average,
            }

            /// Idle time after which the instrument switches itself off (never while a gateway holds the port).
            public enum AutoOff
            {
                Never, Min5, Min10, Min30,
            }

            /// Sample rate of the gap-free stream; Off: no stream.
            public enum StreamRate
            {
                Off, SPS1k, SPS2k, SPS5k, SPS10k, SPS20k, SPS50k, SPS100k, SPS200k, SPS500k,
            }

            /// A key of the front panel.
            public enum Key
            {
                Power, Run, Up, Down, Mode, Auto, WheelRight, WheelPress, WheelLeft,
            }

            /// Volts at the probe tip, 0.1 mV steps. The input can not reach beyond ±999.9999 V.
            public class Volts { [Decimal(7, 4)] decimal TYPEDEF; }

            /// Volts between two levels of a signal: up to twice the reach of one.
            public class VoltsSpan { [Decimal(8, 4)] decimal TYPEDEF; }

            /// The scale the samples of a Frame or of the stream were taken with.
            public class Scale
            {
                VoltsDiv                  volts_div;
                Probe                     probe;
                CouplingAcDc                  coupling;
                [MinMax(28, 228)] byte    zero_code; // ADC code of 0 V
            }

            /// How a capture was taken.
            public class Acquisition
            {
                Scale                             scale;
                BasicTriggerMode                       trigger_mode;
                Edge                              edge;
                byte                              trigger_level;  // ADC code
                bool                              triggered;      // false: Auto mode showed a capture without a trigger
                [MinMax(0, MAX_FRAME)] ushort     trigger_index;  // samples[trigger_index] is the trigger point
                [MinMax(0, 4094)] ushort          offset_pwm;     // the offset voltage the front end had, for calibration work
            }

            /// Time base. Send only the fields to change.
            public class Horizontal
            {
                TimeDiv?                  time_div;
                [MinMax(0, 299)] ushort?  trigger_position; // screen column of the trigger point
            }

            /// Input channel. Send only the fields to change.
            public class Vertical
            {
                VoltsDiv?                 volts_div;
                [MinMax(-100, 100)] sbyte? offset;          // of 0 V from the screen centre, in ADC codes
                CouplingAcDc?                 coupling;
                Probe?                    probe;
                Smoothing?                smoothing;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode? mode;
                Edge?        edge;
                byte?        level;   // ADC code
                bool?        running; // acquisition runs; false holds the capture on screen
            }

            /// Signal generator. Send only the fields to change. A field out of range for the waveform is limited.
            public class Generator
            {
                bool?                     on;
                Waveform?                 waveform;
                [MinMax(1, 50000)] ushort? frequency_hz;
                [MinMax(1, 30)] byte?     amplitude_dv;  // peak to peak, in 0.1 V
                [MinMax(0, 31)] byte?     offset_dv;     // centre of the wave, in 0.1 V
                [MinMax(0, 31)] byte?     dc_level_dv;   // level of the DC waveform, in 0.1 V
                [MinMax(1, 99)] byte?     duty_percent;  // square wave only
                [D(GEN_TABLE)] Binary[]?  table;         // one period of the Custom waveform: 0 the lowest point of the wave,
                                                         // 255 the highest; amplitude_dv and offset_dv scale it
            }

            /// The screen and the power settings of the instrument. Send only the fields to change.
            public class Panel
            {
                Measurement?           slot1;      // first measurement of the bottom bar
                Measurement?           slot2;
                Measurement?           slot3;
                AutoOff?               auto_off;
                [MinMax(0, 100)] byte? brightness; // backlight, percent
                ScreenView?            view;       // the trace, or its spectrum
            }

            /**
                The use of the input. Send only the fields to change. The logic line is high above the threshold and low
                below it, with an eighth of the swing of the signal between them, not less than 3 codes. It comes as far as
                the captures and the stream do: 48 MS/s and 500 kS/s.
            */
            public class Logic
            {
                Inputs?               inputs;
                [MinMax(0, 228)] byte? threshold; // ADC code; 0 - the middle between the lowest and the highest sample
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once: the capture on screen, the
                settings groups, the supply. A new connection is subscribed to nothing; replies come without it.
            */
            public class Subscription
            {
                bool?       frames;       // Frame of every capture shown on the screen
                bool?       measurements; // Measurements of every capture shown
                StreamRate? samples;      // StreamScale, then Samples without gaps ( Lost tells the ones there were ).
                                          // A rate starts the stream anew; while it runs, there are no captures
                bool?       settings;     // Info and a settings group, when it changes
                bool?       health;       // Health, when it changes
            }

            /// Reply to GetState; a subscriber to the settings also gets it when it changes.
            public class Info
            {
                byte major;            // firmware version
                byte minor;
                byte patch;
                bool factory_cal;      // the factory calibration of the input was read
                bool auto_zeroed;      // an auto-zero result is in use
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                BatteryVolts           battery;
                [MinMax(0, 100)] byte  battery_percent;
            }

            /// One capture, as shown on the screen. Stored as it is in a capture file.
            public class Frame
            {
                Acquisition                    acquisition;
                [MinMax(1, 48000000)] uint     sample_rate_hz;
                [D(MAX_FRAME)] Binary[,,]      samples;       // ADC codes
                [D(MAX_FRAME), MinMax(-8, 7)] sbyte[,,]? fine; // sixteenths of a code on top of samples; absent: smoothing Off
            }

            /// Frequency and positive duty cycle of the signal. Absent: no full period on the screen.
            public class Timing
            {
                float?   frequency_hz;
                Percent? duty_percent;
            }

            /// The highest and the lowest sample.
            public class Extremes
            {
                Volts? max_v;
                Volts? min_v;
            }

            /// Top level minus base level of the signal, and its mean.
            public class Levels
            {
                VoltsSpan? amplitude_v;
                Volts?     average_v;
            }

            /**
                The measurements of the capture shown, averaged as on the screen. An absent value cannot be measured.
                Only independent values travel; the rest follow from them:
                .   period          = 1 / frequency_hz
                .   negative duty   = 100 - duty_percent
                .   positive width  = duty_percent / 100 / frequency_hz
                .   negative width  = (100 - duty_percent) / 100 / frequency_hz
                .   peak to peak    = max_v - min_v
            */
            public class Measurements
            {
                Timing   timing;
                Extremes extremes;
                Levels   levels;
                Volts?   rms_v;
            }

            /**
                The stream started or its scale changed: all the Samples after this pack are taken with it. The
                Gateway also sends it to consoles that watch captures: a rate - another console streams, there are no
                captures; Off - the stream ended.
            */
            public class StreamScale
            {
                StreamRate rate;
                Scale      scale;
            }

            /// Samples of the stream; the header StreamPosition says where they are in it.
            public class Samples
            {
                [D(MAX_SAMPLES)] Binary[,,] samples; // ADC codes
                [D(MAX_SAMPLES), MinMax(-8, 7)] sbyte[,,]? fine; // as in Frame
            }

            /// An action of the Scope ended well. FileSelect tells the file of SaveCapture and DeleteCapture.
            public class Done
            {
                Action action;

                enum Action
                {
                    AutoSet, AutoZero, SaveCapture, SaveSettings, ResetSettings, DeleteCapture,
                    UpdateFirmware, // the image is checked: the instrument installs it and restarts
                    UpdatePage,     // the new page of the network port is on the drive
                }
            }

            /// The network of the instrument. Reply to GetState; sent as it changes to a subscriber of the settings.
            public class Network
            {
                Link                               link;
                uint                               address; // IPv4, the first octet in the high byte; 0 - none yet
                [MinMax(0, MAX_CLIENTS)] byte      clients; // admitted keys

                enum Link
                {
                    NoModule,    // no W5500 answers on the SPI
                    NoMemory,    // the chip has its 96 KB of SRAM only, the network needs the extended one
                    NoCable,
                    Configuring, // waiting for the DHCP server
                    Ready,       // listening on NETWORK_PORT
                }
            }

            /**
                Reply to Pair: what the connection line of the new client is made of,
                .   http://address:NETWORK_PORT/#k=instrument&s=secret      ( the keys in base64url )
                Whoever has the secret controls the instrument.
            */
            public class Paired
            {
                [D(KEY_BYTES)] Binary[] instrument; // the public key of the instrument
                [D(KEY_BYTES)] Binary[] secret;     // the secret key of the client: the instrument keeps the public one only
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    NoCapture,    // there is no capture on screen to save
                    DriveFull,
                    DriveBusy,    // a computer is writing the drive
                    DriveError,
                    NoSuchFile,
                    ZeroFailed,   // auto-zero did not finish; the old calibration stays
                    AdcTimeout,   // a capture did not complete
                    Busy,         // the instrument does another action now
                    BadImage,     // the firmware image is damaged or is not for this instrument
                    UsbOnly,      // the command is taken from the USB port only
                    ClientsFull,  // MAX_CLIENTS are admitted: Unpair first
                    NoNetwork,    // no network module answers, or the chip has no room for it
                    Taken,        // another client came to the network port, or the USB cable: this connection closes
                    BadPage,      // what was sent is no page of the instrument, or it was damaged on the way
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                }
            }

            /// What the instrument keeps in its settings file besides the settings groups ( see SettingsFile ).
            public class Memory
            {
                Wheel wheel;                                         // what the rotary wheel adjusts
                bool  generator_fine_step;
                [D(CAL_SIZE), MinMax(0, 4094)] ushort[]? zero_low;   // offset PWM at offset -100 found by auto-zero, [set][range]; absent: never zeroed
                [D(CAL_SIZE), MinMax(0, 4094)] ushort[]? zero_high;  // the same at offset +100

                enum Wheel { TimeVolts, Offset, TriggerLevel, Generator }
            }

            /// Press a key of the front panel, for the functions that live in its menus.
            public class PressKey
            {
                Key   key;
                Press press;
            }

            /**
                A new firmware for the instrument. The Scope stores the image, checks it, answers Done or Problem,
                installs it and restarts. The factory bootloader is not touched: if anything goes wrong, the
                firmware can be written again over the update drive of the instrument.
            */
            public class UpdateFirmware
            {
                [S(MAX_FIRMWARE_BYTES)] File  image;  // APP_DSO-510_*.bin
            }

            /**
                A new page for the network port. The Scope writes it to its drive as it arrives, beside the one that is
                there, puts it in that one's place ( DSO510.WEB ) once it is checked, and answers Done or Problem. Send it
                before the firmware of the same release: the instrument restarts after that one.
            */
            public class UpdatePage
            {
                [S(MAX_PAGE_BYTES)] File  page;  // DSO510.WEB
            }

            /// Admit one more client to the network port: the Scope makes its keys and answers Paired. Only over USB.
            public class Pair { }

            /// Forget every client of the network port. Only over USB; the Scope answers with Network.
            public class Unpair { }
        }

        /** <see cref='InC'/> */
        struct DSOTC3 : Host
        {
            /// The TCP port the Gateway listens on by default.
            const int NETWORK_PORT = 8513;

            /// Samples of a burst frame.
            const int FRAME_SAMPLES = 600;

            /**
                Of a logic line, in ADC codes: a sample makes the line high at threshold + LOGIC_HYSTERESIS or above, low
                below threshold - LOGIC_HYSTERESIS, else the line stays as it was. The first sample of a capture - high at
                threshold or above.
            */
            const int LOGIC_HYSTERESIS = 32;

            /// The most samples in one Roll pack.
            const int ROLL_SAMPLES = 128;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The longest name of a recording.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns of a RecordingView.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The largest code of the 12-bit ADC.
            const int ADC_MAX = 4095;

            /// Voltage of the largest code.
            const float ADC_REF_V = 2.5f;

            /// Attenuation of the front end.
            const float FRONT_END = 7.843137f;

            /// Time per division. From ms100 on the instrument rolls: no frames, a continuous stream.
            public enum TimeDiv
            {
                us1, us2, us5, us10, us20, us50, us100, us200, us500, ms1, ms2, ms5, ms10, ms20, ms50, ms100, ms200, ms500, s1, s2, s5, s10,
            }

            /// What is on the screen of the instrument.
            public enum Screen
            {
                Starting, Menu, Tester, Scope, Generator, Tools, Settings,
            }

            /// The buttons.
            public enum Button
            {
                Back, Select, Up, Down, Plus, Minus,
                SelectHold, // opens the settings screen
            }

            /// Output of the signal generator.
            public enum Wave
            {
                Sine, Square, Pulse, Triangle, Ramp, Dc,
            }

            /// The vertical settings of the input. Send only the fields to change.
            public class Vertical
            {
                VoltsDiv?                volts_div;
                Probe?                   probe;
                CouplingAcDc?                coupling;
                [MinMax(-99, 99)] sbyte? position; // of the trace on the screen
                bool?                    logic;    // the input is a logic line: its frames are bits, see Frame
                [MinMax(0, 4095)] ushort? threshold; // of a logic line, ADC code; the roll stays samples
            }

            /// Time base.
            public class Horizontal
            {
                TimeDiv? time_div;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode?             mode;
                Edge?                    edge;
                [MinMax(-99, 99)] sbyte? level;   // as on the screen of the instrument
                bool?                    running; // acquisition runs; false holds the picture
            }

            /// The signal generator. Send only the fields to change.
            public class Generator
            {
                Wave?                          wave;
                [MinMax(1, 100000)] uint?      frequency_hz;
                [MinMax(0, 100)] byte?         duty;         // percent
                [MinMax(10, 3300)] ushort?     amplitude_mv; // the output swings from 0 to this
            }

            /// Sent in answer to GetState.
            public class Info
            {
                byte major;
                byte minor;
                byte patch;
            }

            /// What the instrument shows.
            public class Status
            {
                Screen screen;
            }

            /// The calibration of the component tester, kept in the flash of the instrument.
            public class Tester
            {
                [D(6)] float[] stray_pf; // stray capacitance of each pair of test pins
                float          scale_5v;
            }

            /**
                A burst of FRAME_SAMPLES raw samples. Bursts are separate acquisitions, not a gap free stream: capture_sequence ( header CaptureNumber )
                numbers them and a jump tells how many were not sent ( at us1, us2, us5 only the bursts copied for sending
                are counted ). The instrument copies a burst only when it is going to send it.
            */
            public class Frame
            {
                VoltsDiv volts_div;
                TimeDiv  time_div;
                Probe    probe;
                ushort   gain;            // for the conversion to volts
                float    sample_rate_ksps;
                [D(FRAME_SAMPLES)] ushort[,,] samples;       // absent on a logic line
                [D(FRAME_SAMPLES / 8)] Binary[,,] logic_samples; // a logic line: a bit a sample, sample i in bit i % 8 of byte i / 8
            }

            /**
                Samples of the roll mode, gap free: first_index of a pack follows the last sample of the one before,
                else the samples between were lost. Each sample carries its VoltsDiv in the top 4 bits.
            */
            public class Roll
            {
                uint    first_index;
                byte    epoch;   // changes with the time base
                TimeDiv time_div;
                Probe   probe;
                ushort  gain;
                float   sample_rate_ksps;
                [D(ROLL_SAMPLES)] ushort[,,] samples;
            }

            /**
                What was taken and not sent since the Lost before. While a client listens the instrument does not slow down
                and does not stop: converters and time base work as set, the line carries what it can, the rest is counted.
            */
            public class Lost
            {
                uint bursts;  // whole Frames
                uint samples; // of the roll mode
            }

            /// A request that could not be done.
            public class Problem
            {
                Code code;
                enum Code
                {
                    NotScope, // the field is changed only while the scope is on the screen
                    Range,
                    Busy,     // a person is pressing a button
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                    NoRecording,  // told by a gateway: no such recording, or it can not be written
                }
            }

            /// What the instrument sends by itself. Send only the fields to change: everything is off at first.
            public class Subscription
            {
                bool? frames;
                bool? roll;
                bool? settings; // Status, Vertical, Horizontal, Trigger, Generator when they change
            }

            /// A press of a button, as if a person made it.
            public class Press
            {
                Button button;
            }

            /// Writes the calibration of the component tester.
            public class WriteTester
            {
                [D(6)] float[] stray_pf;
                float          scale_5v;
                bool           save;     // into the flash, else until power off
            }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'DSO150.Frame'/>
                    <see cref = 'DSO150.Samples'/>
                    <see cref = 'InC'/>
                */
        struct DSO150 : Host
        {
            /// The most values of the array of a Frame.
            const int MAX_FRAME = 6144;

            /// The most values in one Samples pack of the stream.
            const int MAX_SAMPLES = 512;

            /// The bytes of as many 12-bit codes packed.
            const int MAX_PACKED = MAX_SAMPLES * 3 / 2;

            const int MAX_FRAME_PACKED = MAX_LENGTH * 3 / 2;

            /// The most bytes of the logic line, 8 instants each: in one Samples pack of the stream and in a Frame.
            const int MAX_BITS = 512;

            const int MAX_FRAME_BITS = MAX_LENGTH / 8;

            /// Input ranges of the front end: 0 grounds the input inside the instrument.
            const int RANGES = 12;

            /// Words of the unique id of the chip.
            const int UID_WORDS = 3;

            /// The TCP port the Gateway listens on by default.
            const int NETWORK_PORT = 8570;

            /// The speed of the UART link.
            const int UART_BAUD = 921600;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            // What every DSO150 can do: a program for this instrument knows it, the instrument does not tell it.

            /// The highest rate, instants per second.
            const int MAX_RATE_HZ = 5_142_857;

            /// The shortest and the longest capture, instants.
            const int MIN_LENGTH = 64;

            const int MAX_LENGTH = 4400;

            /// The highest frequency of the test signal, and its two amplitudes, millivolts.
            const int TEST_MAX_HZ = 1_000_000;

            const int TEST_MV     = 3300;

            const int TEST_LOW_MV = 100;

            /// Position of the coupling switch of the instrument: it is mechanical, software only reads it.
            public enum Coupling
            {
                GND, DC, AC,
            }

            /// When a capture is shown.
            public enum TriggerMode
            {
                Free,   // no trigger: captures one after another
                Auto,   // trigger, or show the capture anyway
                Normal, // only on a trigger
                Single, // one trigger, then stop
            }

            /// A control of the front panel: the four buttons as they are printed on the case, and the knob - pressed or turned.
            public enum Key
            {
                VDiv, SecDiv, Trigger, Ok, Knob, TurnLeft, TurnRight,
            }

            /// What and how fast to take. Send only the fields to change.
            public class Horizontal
            {
                [MinMax(1, 5_142_857)] uint? rate_hz;             // wished; the Scope takes the nearest it can make
                [MinMax(64, 6144)] ushort?   length;              // samples of a capture
                [MinMax(0, 1000)] ushort?    pretrigger_permille; // part of the capture before the trigger point
                BasicAcquire?                     acquire;             // how the instants are made of what the converters read
            }

            /// The analog input. Send only the fields to change.
            public class Vertical
            {
                [MinMax(0, RANGES - 1)] byte? input_range; // index into Info.uv_per_code
                Coupling?                     coupling;    // told by the Scope; a console leaves it out
                Inputs?                       inputs;
                // ADC code of the logic line: high from it up, low again a trigger hysteresis below. In Logic the trigger
                // takes it as its level
                [MinMax(0, 4095)] ushort?     threshold;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                TriggerMode?              mode;
                EdgeBoth?                     edge;
                [MinMax(0, 4095)] ushort? level;      // ADC code
                [MinMax(0, 4095)] ushort? hysteresis; // the signal must go this far back before the next trigger
                bool?                     running;    // acquisition runs; false holds the capture
            }

            /// The test signal on the lug of the instrument ( PA7 ). Send only the fields to change.
            public class Generator
            {
                bool?                             on;
                [MinMax(1, 1_000_000)] uint?      frequency_hz;
                [MinMax(0, 1000)] ushort?         duty_permille;
                bool?                             low_amplitude; // 100 mV instead of 3.3 V
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once. A new connection is subscribed to
                nothing; replies come without it.
            */
            public class Subscription
            {
                bool?                        frames;    // Frame of every capture
                [MinMax(0, MAX_RATE_HZ)] uint? stream_hz; // StreamScale, then Samples without gaps ( Lost tells the ones
                                                        // there were ) at about this rate; 0 - no stream. While it runs
                                                        // there are no captures and the screen holds its last trace
                bool?                        stream_8_bit; // the stream carries the upper 8 bits only: twice the rate
                bool?                        settings;     // a settings group, when it changes
            }

            /// The calibration of this instrument, kept in its flash as it is. Written by a console, read back on GetState.
            public class Calibration
            {
                [D(RANGES)] ushort[] zero_dc; // ADC code of 0 V for each range, coupling DC
                [D(RANGES)] ushort[] zero_ac; // the same, coupling AC
                float                gain;    // correction from the 5 V calibration, 1 - none; above 0.5 and below 2, else Rejected
            }

            /// Reply to GetState.
            public class Info
            {
                byte                   major; // firmware version
                byte                   minor;
                byte                   patch;
                [D(UID_WORDS)] uint[]  uid;          // of the chip: the console may keep things per instrument
                [D(RANGES)] float[,,]  uv_per_code;  // microvolts at the input for one ADC code, gain applied
                Board                  board;        // the Fnirsi variant has no USB and no 100 mV test signal
                Panel                  panel;

                enum Board
                {
                    DSO150, // JYE Tech DSO150 and its copies
                    Fnirsi, // the FNIRSI variant of the buttons and of the coupling switch
                }

                enum Panel
                {
                    Unknown, ILI9341, ST7789,
                }
            }

            /// One capture, stored as it is in a capture file.
            public class Frame
            {
                float                            rate_hz;       // instants per second, as made
                ushort                           trigger_index; // the instant of the trigger point
                bool                             triggered;     // false: the capture was taken without a trigger
                BasicAcquire                          acquire;       // Peak: two values an instant, the lowest and the highest
                [MinMax(0, RANGES - 1)] byte     input_range;
                Coupling                         coupling;
                [D(MAX_FRAME)] ushort[,,]?       codes;         // sixteenths of a code: average and peak
                // a capture as the converter gave it, 12-bit codes two in three bytes ( as in Samples ): half as many
                // captures again through the same line
                [D(MAX_FRAME_PACKED)] Binary[,,]? packed;
                // Inputs.Logic: the line, 8 instants a byte, the first one in bit 0
                [D(MAX_FRAME_BITS)] Binary[,,]?   bits;
            }

            /// The stream started or changed: all the Samples after this pack are taken with it.
            public class StreamScale
            {
                float                        rate_hz; // instants per second, as made; 0 - the stream ended
                [MinMax(0, RANGES - 1)] byte input_range;
                Coupling                     coupling;
            }

            /// Samples of the stream; the header StreamPosition says where they are in it.
            public class Samples
            {
                [D(MAX_SAMPLES)] ushort[,,]? codes;  // sixteenths of a code: an averaged stream
                [D(MAX_SAMPLES)] Binary[,,]? high;   // the upper 8 bits ( stream_8_bit )
                // 12-bit codes as the converter gives them, two in three bytes: a & 0xFF, a >> 8 | ( b & 0xF ) << 4,
                // b >> 4; a sample is code * 16. A stream without averaging comes so: half as fast again
                [D(MAX_PACKED)]  Binary[,,]? packed;
                [D(MAX_BITS)]    Binary[,,]? bits;   // Inputs.Logic: 8 instants a byte, the first one in bit 0
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    FlashFailed,   // the calibration was not written
                    Busy,
                    Rejected,      // a value is out of its limits: nothing was written
                    NoInstrument,  // told by a gateway that has no instrument: it gives its recordings only
                    FileError,     // told by a gateway: no such recording, or it could not be written
                }
            }

            /// Press a key of the front panel, for what lives in the menus of the instrument; a dark screen comes back.
            public class PressKey
            {
                Key   key;
                Press press;
            }

            /**
                The speed of the UART from now on, for the program that holds the port. The Scope answers Done at the
                old speed and then changes; a break brings UART_BAUD back. Over USB it means nothing.
            */
            public class LineSpeed
            {
                [MinMax(9600, 4_500_000)] uint baud;
            }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'FNIRSI1013D.Frame'/>
                    <see cref = 'InC'/>
                */
        struct FNIRSI1013D : Host
        {
            /// Sample clock of the ADC: every time in this protocol is counted in its periods of 5 ns unless said otherwise.
            const int CLOCK_HZ = 200000000;

            /// The most samples of one channel in a capture.
            const int MAX_SAMPLES = 16384;

            /// The most bytes of one channel in a Frame.
            const int MAX_BYTES = 16384;

            /// The most bytes in one StreamData pack.
            const int STREAM_CHUNK = 32768;

            /// The most segments of a segmented capture.
            const int MAX_SEGMENTS = 256;

            /// The most files listed in one Files pack.
            const int MAX_FILES = 1024;

            /// The largest file read from the card, in bytes ( a screenshot is 768 KB ).
            const long MAX_FILE_BYTES = 4 * 1024 * 1024;

            /// The largest firmware image, in bytes ( it is held in the memory of the instrument until it is checked ).
            const long MAX_FIRMWARE_BYTES = 2 * 1024 * 1024;

            /// Screen of the instrument.
            const int SCREEN_WIDTH = 800;

            const int SCREEN_HEIGHT = 480;

            /// The TCP port of the Gateway by default.
            const int GATEWAY_PORT = 8540;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// Input channel.
            public enum ChannelName
            {
                CH1, CH2,
            }

            /// Vertical scale. The probe factor multiplies it.
            public enum VoltsDiv
            {
                V5, V2_5, V1, mV500, mV200, mV100, mV50,
            }

            /**
                What the console makes of an input: an oscilloscope channel, or a line of a logic analyzer. The instrument has
                no digital inputs and samples the same either way, so any of the two channels is either of the two. A line's
                bits come from its trace by a threshold: Logic - halfway between the levels seen, the others - that of the
                logic of that voltage. The instrument keeps the choice so that every console shows the same.
            */
            public enum InputMode
            {
                Analog, Logic, Logic1V8, Logic3V3, Logic5V,
            }

            /// Attenuation of the probe in use. It changes nothing in the instrument but the numbers shown.
            public enum Probe
            {
                X0_5, X1, X10, X20, X50, X100, X1000,
            }

            /// Horizontal scale of the screen.
            public enum TimeDiv
            {
                roll_s50, roll_s20, roll_s10, roll_s5, roll_s2, roll_s1, roll_ms500, roll_ms200, roll_ms100, roll_ms50, roll_ms20,
                ms200, ms100, ms50, ms20, ms10, ms5, ms2, ms1, us500, us200, us100, us50, us20, us10, us5,
                us2, us1, ns500, ns200, ns100, ns50, ns20, ns10, ns5,
            }

            /**
                Decimation filter of the FPGA, at sample rates below CLOCK_HZ: all the ADC reads goes into the samples
                instead of every n-th reading. With a filter a capture holds 16 bits a sample and half as many samples.
                Peak: the lowest and the highest reading of every interval.
            */
            public enum Filter
            {
                Off, Boxcar, CIC2, CIC3, Peak,
            }

            /// What the trigger watches. EXT is the pin of the generator: it can not do both.
            public enum TriggerSource
            {
                CH1, CH2, EXT,
            }

            /// When a capture ends.
            public enum TriggerMode
            {
                Auto,   // trigger, or take the capture anyway
                Single, // one trigger, then stop
                Normal, // only on a trigger
            }

            /// What fires the trigger.
            public enum TriggerType
            {
                Edge,       // the slope at the level
                PulseWidth, // a pulse shorter ( longer ) than Trigger.count samples; fires on its trailing edge
                NthEdge,    // the edge number Trigger.count after Arm, or after Trigger.idle samples without one
                Timeout,    // the level held for Trigger.count samples after the edge
            }

            /// What Arm takes.
            public enum SequenceMode
            {
                Off,      // one capture
                Segments, // Sequence.count captures one after another, each a segment of the memory
                Average,  // the sum of Sequence.records captures
            }

            /// How the bytes of samples are laid out.
            public enum Layout
            {
                Raw8,    // one byte a sample
                Wide16,  // two bytes a sample, the low one first
                Peak,    // two bytes a sample: the lowest, then the highest reading of its interval
                Sum16,   // two bytes a sample, the low one first: the sum of Capture.records readings
                Sum32,   // four bytes a sample, the low one first: the sum of Capture.records 16-bit samples
            }

            /// Where a capture comes from.
            public enum Origin
            {
                Screen, // the instrument's own acquisition, as shown on its screen
                Host,   // asked for with Arm
            }

            /// How the stream carries a sample.
            public enum StreamFormat
            {
                Raw8,   // one byte a sample, Filter Off
                High8,  // one byte a sample: the high byte of the filtered sample ( raw of the volts: byte * 256 + 128 )
                Wide16, // two bytes a sample of the filtered signal, the low one first
                Peak,   // two bytes: the lowest, then the highest reading of the interval
            }

            /// Time the hardware counter counts for.
            public enum CounterGate
            {
                Off, ms10, ms100, s1,
            }

            /// What the hardware counter counts.
            public enum CounterSource
            {
                Trigger, CH1, CH2, EXT,
            }

            /// A folder of the instrument's card.
            public enum Folder
            {
                Pictures,  // screenshots, .bmp
                Waveforms, // saved waveforms, .wav
            }

            /// How the gain and zero of a sample's ADC core turn it into a code.
            public class AdcCore
            {
                uint gain;   // Q24
                int  offset; // Q16
            }

            /// Everything a client needs to turn the samples of one channel into volts.
            public class Scaling
            {
                VoltsDiv volts_div;
                Probe    probe;
                CouplingDcAc coupling;
                bool     invert;
                uint     uv_per_code_q8; // microvolts of one ADC code at a 1x probe, times 256
                int      zero_q8;        // the code of 0 V, times 256, before invert
                bool     clipped;        // the signal reached an end of the ADC
                AdcCore  even;           // of samples 0, 2, 4 ...
                AdcCore  odd;            // of samples 1, 3, 5 ...
            }

            /// How a capture was taken.
            public class Capture
            {
                Origin                            origin;
                uint                              sample_interval; // between two samples of a channel, in periods of 5 ns
                Filter                            filter;
                bool                              fir;             // the filter's compensation FIR
                [MinMax(0, MAX_SAMPLES)] ushort   samples;         // of each channel
                [MinMax(0, MAX_SAMPLES)] ushort   pretrigger;      // sample number `pretrigger` is the trigger point
                TriggerSource                     source;
                TriggerType                       kind;
                Edge                              edge;
                byte                              level;           // ADC code
                TriggerMode                       mode;
                bool                              triggered;       // false: Auto mode took a capture without a trigger
                [MinMax(1, 65_536)] uint          records;         // captures summed, 1 outside SequenceMode.Average
                ushort?                           segment;         // the number of the segment, in SequenceMode.Segments
            }

            /**
                One capture. A channel that is switched off is absent. Sent to a subscriber of frames after every capture of
                the screen as fast as the link allows ( captures in between are dropped ), and after Arm.
            */
            public class Frame
            {
                Capture                        capture;
                Layout                         layout;
                Scaling?                       scaling1;
                Scaling?                       scaling2;
                [D(MAX_BYTES)] Binary[,,]?     ch1;
                [D(MAX_BYTES)] Binary[,,]?     ch2;
                [MinMax(0, 3)] byte            lines;    // channels that are logic lines ( bit 0 - ch1, bit 1 - ch2 ): their array holds
                                                        // a bit a sample, sample i in bit i & 7 of byte i >> 3, not what layout says
                byte?                          level1;   // of a logic line: the ADC code it was cut at, as Trigger.level takes one
                byte?                          level2;
            }

            /// Settings of one input channel. Send only the fields to change besides `channel`.
            public class Channel
            {
                ChannelName                   channel;
                bool?                         on;
                VoltsDiv?                     volts_div;
                CouplingDcAc?                     coupling;
                bool?                         invert;
                Probe?                        probe;
                [MinMax(-200, 200)] short?    offset; // of 0 V above the middle of the ADC range, in ADC codes
                InputMode?                    mode;   // not kept over a power off: Analog after it
            }

            /// Time base and filter. Send only the fields to change. time_div sets the divider; a divider wins over it.
            public class Horizontal
            {
                TimeDiv?                        time_div;
                [MinMax(0, 1048575)] uint?      divider; // a sample every divider + 1 periods of 5 ns ( with a filter: see Capture )
                Filter?                         filter;
                bool?                           fir;
            }

            /// Trigger and record. Send only the fields to change. In SequenceMode.Segments a record that no longer fits its
            /// slot ( samples, or a filter of Horizontal ) makes the slot grow and the count shrink, and the Sequence is told.
            /// samples that no slot holds: Problem BadArgument.
            public class Trigger
            {
                TriggerSource?                      source;
                Edge?                               edge;
                byte?                               level;      // ADC code of the source channel
                TriggerMode?                        mode;
                [MinMax(80, 16382)] ushort?         samples;    // of one capture, even; 8190 at most with a filter
                [MinMax(0, 16380)] ushort?          pretrigger; // even, samples before the trigger point
                TriggerType?                        kind;
                bool?                               longer;     // PulseWidth: longer than count, else shorter
                [MinMax(0, 16777215)] uint?         count;      // PulseWidth, Timeout: samples; NthEdge: edges, 65535 at most
                [MinMax(0, 16777215)] uint?         idle;       // NthEdge: samples without an edge before counting, 0 - from Arm
                uint?                               holdoff;    // after a capture before the next may trigger, in periods of 5 ns
                bool?                               running;    // the instrument's own acquisition: the RUN / STOP button
            }

            /// What Arm takes: one capture, many in a row, or their sum. Send only the fields to change.
            public class Sequence
            {
                SequenceMode?                   mode;
                bool?                           circular; // Segments: go on round the memory until Stop
                [MinMax(5, 12)] byte?           slot;     // Segments: each takes 2^slot words of the 8192 of the memory
                [MinMax(1, 2048)] ushort?       count;    // Segments: how many; Average: positions of the averaging
                [MinMax(1, 65536)] uint?        records;  // Average: captures summed
                uint?                           holdoff;  // wait before each restart, in nanoseconds
            }

            /// Square wave generator ( the calibration pin ). Send only the fields to change.
            public class Generator
            {
                bool?                                   on;
                [MinMax(24, 25000000000)] ulong?        frequency_mhz; // millihertz
                [MinMax(0, 10000)] ushort?              duty;          // high time in 1/100 of a percent
            }

            /// The hardware frequency counter. Send only the fields to change.
            public class CounterSetup
            {
                CounterGate?   gate;
                CounterSource? source;
                byte?          level;      // ADC code, 0 - found from the signal
                byte?          hysteresis; // ADC codes, 0 - found from the signal
            }

            /**
                A result of the hardware counter. Frequency = events * CLOCK_HZ / period, mean high time per period =
                width / events / CLOCK_HZ.
            */
            public class Counter
            {
                uint          sequence; // of the result
                CounterSource source;   // what was counted: CH1, CH2 or EXT
                CounterGate   gate;
                bool          valid;    // false: no signal or thresholds that do not fit it
                bool          coarse;   // counted at a reduced sample rate
                uint          events;
                uint          period;   // of the events, in periods of 5 ns
                uint          width;    // high time, in periods of 5 ns
                byte          min;      // ADC code
                byte          max;
                byte          level;    // thresholds used
                byte          hysteresis;
            }

            /// Screen and sound of the instrument. Send only the fields to change.
            public class Panel
            {
                [MinMax(0, 100)] byte? brightness;      // of the backlight, percent
                [MinMax(0, 100)] byte? grid_brightness;
            }

            /// The position of a chunk in the stream. Samples of `channels` follow word by word.
            public class StreamData
            {
                uint                              word;     // the number of the first word since the start, lost ones counted
                bool                              gap;      // words were lost before this chunk: the link was too slow
                [D(STREAM_CHUNK)] Binary[,,]      data;     // see StreamInfo
                ushort?                           words;    // present when StreamInfo.bits: data holds that many words
            }

            /**
                The stream started. Its data is a run of words: for each enabled channel in the order CH1, CH2 one word
                holds two samples in format Raw8 ( the even core first ) and one sample otherwise. A word lasts
                word_interval periods of 5 ns.
            */
            public class StreamInfo
            {
                StreamFormat  format;
                uint          word_interval;
                Filter        filter;
                bool          fir;
                Scaling?      scaling1; // absent: the channel is not in the stream
                Scaling?      scaling2;
                bool          bits;     // every channel taken is a logic line and the format is Raw8 or High8: data holds a bit in
                                        // place of each byte, in the same order, sample i in bit i & 7 of byte i >> 3
            }

            /// The stream ended.
            public class StreamEnd
            {
                ulongJS words;    // taken from the FPGA
                ulongJS sent_bytes;
                uint  gaps;
                uint  duration_ms;
            }

            /**
                What the instrument sends by itself. Send only the fields to change; the Scope answers with the whole
                subscription as it is now. Subscribing sends the present values at once. A new connection is subscribed
                to nothing; replies come without it.
            */
            public class Subscription
            {
                bool? frames;   // Frame of every capture of the screen
                bool? settings; // Info and a settings group, when it changes
                bool? health;   // Health, when it changes
                bool? counter;  // Counter, every new result
            }

            /// A file of a folder of the card.
            public class FileEntry
            {
                ushort file; // the number in its name
                [MinMax(0, MAX_FILE_BYTES)] uint bytes;
            }

            /// Reply to GetState; a subscriber to the settings also gets it when it changes.
            public class Info
            {
                byte    major;         // firmware version
                byte    minor;
                byte    patch;
                ushort  fpga;          // version of the bitstream in the FPGA
                ushort  fpga_needed;   // version the firmware is built for: captures need them equal
                bool    calibrated;    // the calibration of the inputs was read from the card
                uint    card_sectors;  // 0 - no card
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                [MinMax(0, 100)] byte battery_percent;
                bool                  charging;
                byte?                 temperature;  // of the clock chip, degrees Celsius; absent: no clock chip
                uint                  uptime_s;
                uint                  dropped_frames; // captures not sent because the link was busy
            }

            /// The segments of a segmented capture: when each began. ReadSegment reads their samples.
            public class Segments
            {
                uint                                 capture;   // capture_sequence ( header CaptureNumber ) of the run
                [D(MAX_SEGMENTS)] Segment[,,]        segments;
            }

            /// One segment.
            public class Segment
            {
                ulongJS time;      // since Arm, in periods of 5 ns
                bool  triggered;
            }

            /// Reply to ListFiles: the files of the folder, the newest first.
            public class Files
            {
                Folder                              folder;
                uint                                free_kb;
                [D(MAX_FILES)] FileEntry[,,]        files;
            }

            /// Reply to ReadFile.
            public class FileData
            {
                Folder                   folder;
                ushort                   file;
                [S(MAX_FILE_BYTES)] File data;
            }

            /// Reply to ReadScreen: SCREEN_WIDTH x SCREEN_HEIGHT pixels, RGB565, row by row.
            public class Screen
            {
                [S(SCREEN_WIDTH * SCREEN_HEIGHT * 2)] File pixels;
            }

            /// Reply to GetReport: the diagnostics report of the instrument, text.
            public class Report
            {
                [S(MAX_FILE_BYTES)] File text;
            }

            /// A command without a reply of its own ended well.
            public class Done
            {
                Action  action;
                ushort  file; // of SavePicture, SaveWaveform, DeleteFile; of Stop: 1 - a gateway's stream goes on for other consoles; else 0

                enum Action
                {
                    AutoSet, Stop, Force, SavePicture, SaveWaveform, DeleteFile, SetClock, SaveSettings, ResetSettings,
                    UpdateFirmware, Restart, EnterFel,
                }
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    BadArgument,  // a value out of its range, or a combination the hardware can not do
                    Busy,         // calibration, saving or the USB drive mode of the instrument hold it
                    WrongState,   // not now: a capture runs, the screen shows another view, a stream runs
                    FpgaMismatch, // the bitstream in the FPGA is not the one the firmware needs
                    FpgaError,    // the FPGA does not answer
                    NoCard,
                    CardError,
                    CardFull,
                    NoSuchFile,
                    BadImage,     // the firmware image is damaged or is not for this instrument
                    TooLarge,
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                }
            }

            /**
                Take a capture ( or a sequence of them, see Sequence ) with the present settings. The instrument's own
                acquisition stops. Answered with a Frame; in SequenceMode.Segments with Segments.
            */
            public class Arm { }

            /// Ask for one record of the last Arm with a Sequence: the segment of that number, or the averaging position.
            /// Answered with a Frame.
            public class ReadSegment
            {
                ushort segment;
            }

            /**
                Send the samples as they are taken: StreamInfo, then StreamData until Stop or for duration_ms, then
                StreamEnd. The instrument's own acquisition stops. Up to about 500 KB a second goes without gaps; above that
                what the link does not carry is lost and counted ( StreamData.gap, StreamEnd.gaps ).
            */
            public class StreamStart
            {
                bool                            ch1;
                bool                            ch2;
                StreamFormat                    format;
                [MinMax(0, 1048575)] uint       divider;     // a sample every divider + 1 periods of 5 ns
                uint                            duration_ms; // 0 - until Stop
            }

            /// Save the screen to the card as a picture ( Done tells its number ).
            public class SavePicture { }

            /// Save the capture on the screen to the card as a waveform the instrument can load.
            public class SaveWaveform { }

            /// Ask for the files of a folder.
            public class ListFiles
            {
                Folder folder;
            }

            /// Ask for one file.
            public class ReadFile
            {
                Folder folder;
                ushort file;
            }

            /// Delete one file.
            public class DeleteFile
            {
                Folder folder;
                ushort file;
            }

            /// Set the clock of the instrument ( the time stamps of its files ).
            public class SetClock
            {
                [MinMax(2000, 2099)] ushort year;
                [MinMax(1, 12)] byte        month;
                [MinMax(1, 31)] byte        day;
                [MinMax(0, 23)] byte        hour;
                [MinMax(0, 59)] byte        minute;
            }

            /// Ask for the diagnostics report.
            public class GetReport { }

            /// Write a firmware image to the card ( see ImageCheck ).
            public class UpdateFirmware
            {
                [S(MAX_FIRMWARE_BYTES)] File image; // fnirsi_1013d.bin
            }

            /// Restart into the FEL mode of the chip's boot ROM, for recovery over USB. The connection drops.
            public class EnterFel { }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>
                */
        struct FNIRSI2C23T : Host
        {
            /// Bytes of the record of the FPGA: both channels, or one channel alone.
            const int RECORD_BYTES = 4096;

            /// The most points in one Roll pack.
            const int ROLL_CHUNK = 64;

            /// Vertical ranges of the input of a channel.
            const int RANGES = 9;

            /// Horizontal divisions of the screen.
            const int X_DIVS = 12;

            /// ADC code of 0 V.
            const int ADC_CENTER = 128;

            /// The lowest and the highest trigger level, ADC codes.
            const int LEVEL_MIN = 12;

            const int LEVEL_MAX = 243;

            /// Hysteresis of a logic line: ADC codes above the threshold that make it 1, and below that make it 0.
            const int LOGIC_HYSTERESIS = 3;

            /// The most bytes of the bits of a capture of logic lines.
            const int LOGIC_BYTES = 512;

            /// The highest threshold of a logic line, millivolts at the tip of the probe; the lowest is its negative.
            const int MAX_THRESHOLD_MV = 32000;

            /// A code of Roll.ranges: nothing was sampled at this point.
            const int ROLL_GAP = 255;

            /// The highest frequency of the generator, hertz.
            const long MAX_GENERATOR_HZ = 2000000;

            /// The TCP port the Gateway listens on by default.
            const int GATEWAY_PORT = 8550;

            /// Points of one period of a waveform a console draws.
            const int GEN_TABLE = 256;

            /// The most points in one LogPoints pack.
            const int LOG_CHUNK = 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// The largest firmware image, in bytes: the application slot of hardware 4.0, the largest one.
            const long MAX_FIRMWARE_BYTES = 0x79000;

            /// Vertical scale, per division. The probe factor multiplies it.
            public enum VoltsDiv
            {
                mV20, mV50, mV100, mV200, mV500, V1, V2, V5, V10,
            }

            /// Horizontal scale, per division.
            public enum TimeDiv
            {
                ns50, ns100, ns200, ns500, us1, us2, us5, us10, us20, us50, us100, us200, us500,
                ms1, ms2, ms5, ms10, ms20, ms50, ms100, ms200, ms500, s1, s2, s5, s10,
            }

            /// When a capture is shown.
            public enum TriggerMode
            {
                Auto,   // trigger, or show the capture anyway
                Normal, // only on a trigger
                Single, // one trigger, then hold
                Free,   // every capture, no trigger
            }

            /// How the screen of the instrument draws the channels.
            public enum Display
            {
                YT, Roll, XY,
            }

            /// Waveform of the signal generator. Arbitrary plays a CSV file of the instrument's drive, or the period a console
            /// drew ( Generator.table ).
            public enum Waveform
            {
                Sine, Square, Sawtooth, HalfWave, FullWave, PositiveStep, ReverseStep, ExpRise, ExpFall, DC, MultiAudio,
                SinkerPulse, Lorentz, Triangle, Noise, Arbitrary,
            }

            /// Frequency sweep of the generator.
            public enum SweepMode
            {
                Off, Linear, Logarithmic,
            }

            /// The shape of the frequency modulation of the generator.
            public enum FmSource
            {
                Sine, Triangle, Square,
            }

            /// The function of the multimeter.
            public enum MeterMode
            {
                Auto, VoltsDC, VoltsAC, Resistance, Diode, Capacitance, LiveWire, Continuity, Celsius, AmpsAC, AmpsDC,
                MilliampsAC, MilliampsDC, Fahrenheit,
            }

            /// The unit of a meter reading.
            public enum Unit
            {
                None, V, mV, A, mA, uA, Ohm, kOhm, MOhm, F, nF, uF, mF, degC, degF,
            }

            /// What the reading of the multimeter is.
            public enum MeterState
            {
                Waiting,   // nothing measured since the function was chosen
                Value,     // `reading` holds it
                Open,      // open circuit or over the range
                Searching, // Auto has not found the function yet
                NoLive,    // live wire detection: no mains
                Live,      // live wire detection: mains
                Other,     // the meter shows letters
            }

            /// The screen of the instrument.
            public enum DeviceMode
            {
                Meter, Scope, Generator,
            }

            /// The screen the instrument starts with.
            public enum StartScreen
            {
                MainMenu, Meter, Scope, Generator,
            }

            /// Idle time after which the instrument switches itself off.
            public enum SleepAfter
            {
                Never, Min10, Min20, Min30,
            }

            /// A key of the front panel.
            public enum Key
            {
                Move, F2, F3, F4, Auto, Menu, Left, Right, Up, Down, Ok, CH1, CH2, Save,
            }

            /// A reading of the multimeter in its unit, with four digits after the point.
            public class MeterValue { [Decimal(9, 4)] decimal TYPEDEF; }

            /// The scale the samples of a channel were taken with.
            public class Scale
            {
                VoltsDiv volts_div;
                Probe    probe;
                CouplingAcDc coupling;
                short?   threshold_mv; // present: the channel is a logic line with this threshold
            }

            /// An input channel: which one, then only the fields to change.
            public class Vertical
            {
                TwoChannels                    channel;
                bool?                      enabled;
                VoltsDiv?                  volts_div;
                Probe?                     probe;
                CouplingAcDc?                  coupling;
                [MinMax(-100, 100)] sbyte? zero_offset; // moves 0 V within the input range
                bool?                      logic;       // the channel is a logic line
                [MinMax(-MAX_THRESHOLD_MV, MAX_THRESHOLD_MV)] short? threshold_mv; // of the logic line, at the tip of the probe
            }

            /// Time base. Send only the fields to change.
            public class Horizontal
            {
                TimeDiv?                   time_div;
                [MinMax(-120, 120)] sbyte? trigger_position; // of the trigger point from the screen centre
                Display?                   display;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                TriggerMode?                           mode;
                Edge?                                  edge;
                TwoChannels?                               source;
                [MinMax(LEVEL_MIN, LEVEL_MAX)] byte?   level;   // ADC code
                bool?                                  running; // acquisition runs; false holds the capture. True arms Single anew
            }

            /// Signal generator. Send only the fields to change.
            public class Generator
            {
                bool?                                   on;
                Waveform?                               waveform;
                [MinMax(1, MAX_GENERATOR_HZ)] uint?     frequency_hz;
                [MinMax(1, 100)] byte?                  duty_percent;  // square wave
                [MinMax(1, 33)] byte?                   amplitude_dv;  // peak to peak, in 0.1 V
                SweepMode?                              sweep;
                [MinMax(0, MAX_GENERATOR_HZ)] uint?     sweep_start_hz;
                [MinMax(0, MAX_GENERATOR_HZ)] uint?     sweep_stop_hz;
                [MinMax(100, 9999)] ushort?             sweep_ms;
                bool?                                   fm;            // frequency modulation; excludes the sweep
                FmSource?                               fm_source;
                [MinMax(1, 10)] byte?                   fm_hz;
                // one period drawn by a console: 0 the lowest point of the wave, 255 the highest; amplitude_dv scales it.
                // Sending it makes the waveform Arbitrary; choosing Arbitrary without it plays the CSV file of the drive
                [D(GEN_TABLE)] Binary[]?                table;
            }

            /// The multimeter. Send only the fields to change.
            public class Meter
            {
                MeterMode? mode;
                bool?      hold;     // the screen keeps a reading
                bool?      relative; // the screen shows the difference from the reading taken when this was set
            }

            /// The screen and the power settings of the instrument. Send only the fields to change.
            public class Panel
            {
                DeviceMode?          mode;
                [MinMax(0, 4)] byte? brightness;
                [MinMax(0, 4)] byte? beep_volume;
                SleepAfter?          sleep;
                StartScreen?         startup;
            }

            /**
                Reply to GetState: which build of the instrument this is. A console is made for this instrument and
                knows its channels, ranges and functions; here is only what differs between its builds and units.
            */
            public class Info
            {
                [MinMax(2000, 2255)] ushort version_year;  // of the firmware
                [MinMax(1, 12)] byte     version_month;
                byte                     version_patch;
                bool                     hw40;          // hardware 4.0 and newer: software trigger, no single channel record, no peak detect
                byte                     adc_tick_ns;   // nanoseconds of one ADC sample at the fastest time base
                [D(RANGES)] float[,,]    ch1_mv_per_code; // of each VoltsDiv, without the probe factor
                [D(RANGES)] float[,,]    ch2_mv_per_code;
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                BatteryVolts          battery;
                [MinMax(0, 100)] byte battery_percent;
                bool                  charging;
            }

            /**
                One capture. `samples` is the record of the FPGA as it is:
                .   both channels:    CH1, CH2, CH1, CH2, ...
                .   mono:             every byte belongs to the channel `mono`
                .   peak:             groups of min CH1, min CH2, max CH1, max CH2
                A channel that is off has no scale.

                When every channel taken is a logic line, and there is no peak, `logic` holds their bits instead of
                `samples`, the first sample in the lowest bit:
                .   both channels:    bit 2 i is CH1 of sample i, bit 2 i + 1 is CH2
                .   mono:             bit i is sample i
            */
            public class Frame
            {
                TimeDiv                          time_div;
                float                            sample_interval_ns; // of one channel
                TriggerMode                      trigger_mode;
                Edge                             edge;
                TwoChannels                          source;
                byte                             level;              // ADC code
                [MinMax(0, RECORD_BYTES)] ushort? trigger_index;     // sample of the channel at the trigger point; absent: not triggered
                TwoChannels?                         mono;
                bool                             peak;
                bool                             running;            // false: the capture is held
                Scale?                           ch1;
                Scale?                           ch2;
                [D(RECORD_BYTES)] Binary[,,]?    samples;
                [D(LOGIC_BYTES)] Binary[,,]?     logic;
            }

            /**
                Points of the slow roll, both channels at each, in the order of sampling. A range is the VoltsDiv the
                point was sampled with, of CH1 in the low four bits and of CH2 in the high four, each plus one;
                ROLL_GAP: nothing was sampled.
            */
            public class Roll
            {
                uint                        first;       // number of the first point since the roll started
                TimeDiv                     time_div;
                ushort                      interval_ms; // between points
                Scale?                      ch1;
                Scale?                      ch2;
                [D(ROLL_CHUNK)] Binary[,,]? ch1_samples;
                [D(ROLL_CHUNK)] Binary[,,]? ch2_samples;
                [D(ROLL_CHUNK)] Binary[,,]? ranges;
            }

            /// A reading of the multimeter.
            public class MeterReading
            {
                MeterMode   mode;
                MeterState  state;
                Unit        unit;
                MeterValue? reading;    // absent: state is not Value
                bool        ac;
                bool        continuity; // diode and continuity functions: the circuit is closed
            }

            /// The update of the firmware, from the drive of the instrument or from a console ( UpdateFirmware ). Reply to
            /// GetState; sent as it changes.
            public class UpdateStatus
            {
                State state;
                Error error;
                [MinMax(0, MAX_FIRMWARE_BYTES)] uint staged_bytes;
                [MinMax(0, MAX_FIRMWARE_BYTES)] uint expected_bytes;

                enum State
                {
                    Idle, Staging, Ready, Failed, Applying,
                }

                enum Error
                {
                    None, TooLarge, BadVectors, FlashFailed, Incomplete, BatteryLow, LogoBackupFailed,
                }
            }

            /// The picture of the screen is on the drive of the instrument.
            public class ScreenshotSaved { }

            /// AutoZero is over; `ok` false: it did not finish and the old calibration stays.
            public class ZeroDone
            {
                bool ok;
            }

            /// An action of the Scope ended well. FileSelect tells the file of SaveCapture and DeleteCapture.
            public class Done
            {
                Action action;

                enum Action
                {
                    SaveCapture, DeleteCapture,
                    UpdateFirmware, // the image is checked: the instrument installs it and restarts
                }
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    Busy,          // the instrument or the computer uses the drive
                    NoVolume,      // the drive has no file system
                    DirectoryFull,
                    DriveFull,
                    WriteFailed,
                    WrongScreen,   // the command needs another screen of the instrument
                    NoInstrument,  // told by a gateway that has no instrument: it gives its recordings only
                    NoRecording,   // told by the gateway: no recording of that name, or the file cannot be read or written
                    NoCapture,     // there is no capture to save
                    NoSuchFile,    // no capture file of that number
                    UpdateFailed,  // the new firmware is not installed: UpdateStatus says why
                }
            }

            /// Press a key of the front panel, for the functions that live in its menus.
            public class PressKey
            {
                Key  key;
                bool held; // a long press; keys without a long function take it as a short one
            }

            /// Save the picture of the screen to the drive of the instrument.
            public class Screenshot { }

            /**
                A new firmware for the instrument. The Scope stores the image beside the running one, checks it, answers
                Done or Problem, installs it and restarts. The factory bootloader is not touched: a transfer that breaks
                off changes nothing, and an install cut short leaves the bootloader's drive for the firmware.
            */
            public class UpdateFirmware
            {
                [S(MAX_FIRMWARE_BYTES)] File image; // F2C23T-*.bin of this hardware
            }
        }

        /**
                    The instrument.
                */
                /**
                    <see cref = 'InC'/>--
                    <see cref = 'FNIRSI2C53T.Frame'/>
                    <see cref = 'InC'/>
                */
        struct FNIRSI2C53T : Host
        {
            /// Samples of one channel in a Frame: the whole record of the FPGA.
            const int RECORD = 1024;

            /// Samples of the ADC in one vertical division of the screen.
            const int CODES_PER_DIV = 32;

            /// Samples in one horizontal division of the screen.
            const int SAMPLES_PER_DIV = 32;

            /// ADC code of 0 V, nominally. A real channel sits elsewhere, differently on every range: see Info.ch1_zero and
            /// Scale.zero; this is what is assumed of a range whose zero was never measured ( AutoZero ).
            const int ADC_CENTER = 128;

            /// A sample at or below this code is on the lower rail.
            const int CLIP_LOW = 3;

            /// A sample at or above this code is on the upper rail.
            const int CLIP_HIGH = 227;

            /// Steps of `fine` in one ADC code.
            const int FINE_STEPS = 256;

            /// Time base codes of the FPGA.
            const int TIMEBASES = 21;

            /// Vertical ranges of the input of a channel.
            const int RANGES = 10;

            /// The lowest trigger level, in 1/16 of an ADC code.
            const int LEVEL_MIN = 16;

            /// The highest trigger level, in 1/16 of an ADC code.
            const int LEVEL_MAX = 4064;

            /// The furthest left the trigger point can be set: screen columns, the screen is 0..319.
            const int TRIGGER_COLUMN_MIN = -57184;

            /// The furthest right the trigger point can be set.
            const int TRIGGER_COLUMN_MAX = 1008;

            /// The TCP port the Gateway listens on by default.
            const int GATEWAY_PORT = 8520;

            /// The largest firmware image, in bytes.
            const long MAX_FIRMWARE_BYTES = 740 * 1024;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The longest name of a recording of the gateway, in characters.
            const int MAX_NAME = 64;

            /// The most recordings listed in one Recordings pack.
            const int MAX_LISTED = 256;

            /// The most columns a window of a recording is drawn with: its line has two points a column.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of a window of a recording given as a data file.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            /// Points of one period of the Custom waveform.
            const int GEN_TABLE = 256;

            /**
                What an input is used as. The board has two inputs, both analog; a logic channel is one read as a digital
                line: the instrument takes it the same way, DC coupled, and the client cuts the codes at its threshold.
            */
            public enum InputKind
            {
                Analog, Logic,
            }

            /// How good the gain of a vertical range is known.
            public enum Calibration
            {
                None,        // no number: show codes
                Provisional, // measured on one instrument at low resolution
                Measured,
            }

            /// What the FPGA does with the samples faster than the time base needs. Peak and Average: our own FPGA design only.
            public enum AcquireMode
            {
                Normal,
                Peak,    // the record is pairs of the lowest and the highest sample
                Average,
            }

            /// Waveform of the signal generator.
            public enum Waveform
            {
                Sine, Square, Triangle, Sawtooth, FullWave, HalfWave, Pulse, Noise,
                Custom, // the shape of GeneratorWave
            }

            /// The function of the multimeter.
            public enum MeterMode
            {
                VoltsDC, VoltsAC, MilliampsDC, AmpsDC, MilliampsAC, AmpsAC, Resistance, Continuity, Diode, Capacitance, Temperature,
            }

            /// What the multimeter screen of the instrument shows.
            public enum MeterView
            {
                Big, Graph, Stats, Fuse, Limits,
            }

            /// The unit of a meter reading.
            public enum Unit
            {
                None, V, mV, A, mA, Ohm, kOhm, MOhm, Hz, kHz, MHz, nF, uF, degC, degF,
            }

            /// The screen of the instrument.
            public enum DeviceMode
            {
                Scope, Meter, Generator, Settings,
            }

            /// What the scope screen of the instrument shows.
            public enum ScopeView
            {
                Time, Spectrum, Split, Waterfall, XY,
            }

            /// The mathematics channel of the instrument.
            public enum MathOp
            {
                Add, Subtract, Multiply, InvertCH1, InvertCH2,
            }

            /// Colours of the screen.
            public enum Theme
            {
                DarkBlue, ClassicGreen, HighContrast, NightRed,
            }

            /// Idle time after which the instrument switches itself off ( never while a computer holds the port ).
            public enum AutoOff
            {
                Never, Min5, Min10, Min15, Min30, Min60,
            }

            /// The screen the instrument starts with.
            public enum StartupMode
            {
                Scope, Meter,
            }

            /// Whether the bars of the scope screen stay.
            public enum Bars
            {
                Always, Auto, Off,
            }

            /// A key of the front panel.
            public enum Key
            {
                CH1, CH2, Move, Select, Trigger, Prm, Auto, Save, Menu, Up, Down, Left, Right, Ok, Power,
            }

            /// A place for a firmware image in the external flash of the instrument.
            public enum Slot
            {
                A, B,
            }

            /// Volts of the generator output, 0.01 V steps.
            public class GeneratorVolts { [Decimal(3, 2)] decimal TYPEDEF; }

            /// Hertz of the generator, 0.1 Hz steps.
            public class Hertz { [Decimal(6, 1)] decimal TYPEDEF; }

            /// The scale the samples of a channel were taken with.
            public class Scale
            {
                [MinMax(0, 9)] byte Range;
                Probe               probe;
                CouplingDcAc            coupling;
                float               volts_per_code; // at the connector, without the probe factor; 0 - not calibrated
                InputKind           input;
                [MinMax(LEVEL_MIN, LEVEL_MAX)] ushort? zero; // code of 0 V of this capture, 1/16 of an ADC code; absent: not measured
            }

            /// How a capture was taken.
            public class Acquisition
            {
                float                               sample_rate_hz;
                AcquireMode                         acquire;
                BasicTriggerMode                         trigger_mode;
                Edge                                edge;
                TwoChannels                             source;
                [MinMax(LEVEL_MIN, LEVEL_MAX)] ushort level; // 1/16 of an ADC code
                int?                                trigger_index; // samples[trigger_index] is the trigger point; it may lie outside the record; absent: not triggered
            }

            /// Time base. Send only the fields to change.
            public class Horizontal
            {
                [MinMax(0, 20)] byte?                                      time_base;      // code of the FPGA, see Info.sample_rate_hz
                [MinMax(TRIGGER_COLUMN_MIN, TRIGGER_COLUMN_MAX)] int?      trigger_column; // screen column of the trigger point
                AcquireMode?                                               acquire;
            }

            /// An input channel: which one, then only the fields to change.
            public class Vertical
            {
                TwoChannels             channel;
                bool?               enabled;
                [MinMax(0, 9)] byte? Range;
                CouplingDcAc?           coupling;
                Probe?              probe;
                InputKind?          input;
            }

            /// Trigger. Send only the fields to change.
            public class Trigger
            {
                BasicTriggerMode?                            mode;
                Edge?                                   edge;
                TwoChannels?                                source;  // switching its channel off moves it: the level stays in codes
                [MinMax(LEVEL_MIN, LEVEL_MAX)] ushort?  level;   // 1/16 of an ADC code
                bool?                                   running; // acquisition runs; false holds the capture on screen. True arms Single anew
            }

            /// Signal generator. Send only the fields to change.
            public class Generator
            {
                bool?                  on;
                Waveform?              waveform;
                Hertz?                 frequency_hz; // 0.1 .. 25000
                GeneratorVolts?        amplitude_v;  // peak to peak, 0 .. 3.3
                GeneratorVolts?        offset_v;     // -3.3 .. 3.3
                [MinMax(10, 90)] byte? duty_percent; // Square and Pulse
            }

            /**
                One period of the Custom waveform, both ways: 0 the lowest point of the wave, 255 the highest;
                amplitude_v and offset_v of Generator scale it. The instrument keeps it until it is switched off: after power-on
                it is a sine.
            */
            public class GeneratorWave
            {
                [D(GEN_TABLE)] Binary[] table;
            }

            /// The multimeter. Send only the fields to change.
            public class Meter
            {
                MeterMode? mode;
                MeterView? view;
                bool?      hold;     // the screen keeps a reading
                bool?      relative; // the screen shows the difference from the reading taken when this was set
            }

            /// The screen and the power settings of the instrument. Send only the fields to change.
            public class Panel
            {
                DeviceMode?  mode;
                ScopeView?   view;
                TwoChannels?     active;      // the channel the keys adjust
                bool?        math;
                MathOp?      math_op;
                bool?        persistence;
                Bars?        bars;
                Theme?       theme;
                AutoOff?     auto_off;
                StartupMode? startup;
            }

            /// The light of the screen, both ways. It is not kept: after power-on it is full.
            public class Backlight
            {
                [MinMax(0, 100)] byte percent; // 0 - dark until a button of the instrument is pressed
            }

            /// Reply to GetState; a subscriber to the settings also gets it when it changes.
            public class Info
            {
                [D(+31)] string             build;          // the firmware: "OpenScope <date> <time>"
                bool                        captures;       // this build takes live captures
                bool                        own_fpga;       // our FPGA design: Peak, Average, off-screen trigger
                bool                        spectrum;       // this build has the Spectrum, Split and Waterfall views
                [D(TIMEBASES)] float[,,]    sample_rate_hz; // of each time base code; 0 - unknown
                [D(RANGES)] float[,,]       ch1_volts_per_code; // of each range, at the connector; 0 - not calibrated
                [D(RANGES)] float[,,]       ch2_volts_per_code;
                [D(RANGES)] Calibration[,,] calibration;    // of each range
                [D(RANGES)] ushort[,,]      ch1_zero;       // code of 0 V of each range, 1/16 of an ADC code; 0 - not measured
                [D(RANGES)] ushort[,,]      ch2_zero;
            }

            /// Supply of the instrument. Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                BatteryVolts           battery;
                [MinMax(0, 100)] byte  battery_percent;
                bool                   charging;
                bool                   critical;
                uint                   uptime_s;
                ushort                 usb_stalls; // sends the computer did not take in time
                ushort                 usb_heals;  // restarts of a stuck USB send
            }

            /// One capture. Stored as it is in a data file. A channel that is off has no scale and no samples.
            public class Frame
            {
                Acquisition             acquisition;
                Scale?                  ch1;
                Scale?                  ch2;
                [D(RECORD)] Binary[,,]? ch1_samples; // ADC codes
                [D(RECORD)] Binary[,,]? ch2_samples;
                [D(RECORD)] sbyte[,,]?  ch1_fine;    // 1/FINE_STEPS of a code on top of the samples; absent: not averaged
                [D(RECORD)] sbyte[,,]?  ch2_fine;
                uint                    skipped;     // captures taken since the Frame before this one and not sent
            }

            /// A reading of the multimeter.
            public class MeterReading
            {
                MeterMode           mode;
                Result              result;
                Unit                unit;
                [MinMax(0, 4)] byte decimals;   // digits after the point the instrument shows
                float?              value;      // signed, in `unit`; absent: result has no number
                float?              reference;  // relative mode: the screen shows value - reference
                bool                ac;
                bool                auto_range;
                bool                hold;

                enum Result
                {
                    None, Normal, Underrange, Overrange, Invalid, Overload, Blank, Continuity,
                }
            }

            /// The firmware images cached in the external flash. Reply to GetState; 0 bytes - the slot is empty.
            public class FirmwareSlots
            {
                [MinMax(0, MAX_FIRMWARE_BYTES)] uint size_a;
                uint crc_a;
                [MinMax(0, MAX_FIRMWARE_BYTES)] uint size_b;
                uint crc_b;
            }

            /// An action of the Scope ended well.
            public class Done
            {
                Action action;

                enum Action
                {
                    MeterAutoSelect, // Meter tells the function it has chosen
                    SaveSettings,
                    UpdateFirmware,  // the image is in its slot and checked: InstallFirmware installs it
                    InstallFirmware, // the instrument installs the image and restarts
                    ResetSettings,
                    AutoZero,        // the zero of every range is measured and kept: Info and Scale give it
                }
            }

            /// A command was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    Busy,         // the instrument does another action now
                    Unsupported,  // this build or this FPGA cannot do it
                    Rejected,     // the hardware did not take the setting; it keeps the old one
                    BadImage,     // the firmware image is damaged or is not for this instrument
                    FlashError,   // the external flash failed
                    NoImage,      // the slot holds no checked image
                    SaveFailed,
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                    NoRecording,  // told by the gateway: no recording of that name, or the file cannot be read or written
                    ZeroFailed,   // AutoZero saw a signal or could not store the zero; what was known before stays
                }
            }

            /// Let the multimeter choose its function by what is on the probes ( the meter screen must be on ).
            public class MeterAutoSelect { }

            /// Press a key of the front panel, for the functions that live in its menus.
            public class PressKey
            {
                Key key;
            }

            /**
                A firmware image for the instrument ( header ImageCheck ). The Scope stores it in the slot, checks it
                there and answers Done or Problem. The running firmware is not touched.
            */
            public class UpdateFirmware
            {
                [S(MAX_FIRMWARE_BYTES)] File image;
            }

            /// Install the image of a slot: the Scope answers Done, installs it and restarts. After Done it does so also
            /// when the console has closed the connection meanwhile.
            public class InstallFirmware
            {
                Slot slot;
            }
        }

        /**
                    <see cref = 'InRS'/>--
                    <see cref = 'Hantek2xx2.Frame'/>
                    <see cref = 'Hantek2xx2.ScreenRow'/>
                    <see cref = 'InRS'/>
                */
        struct Hantek2xx2 : Host
        {
            /// Steps of a sample byte in one vertical division of the screen; screen pixels of a horizontal one too.
            const int CODES_PER_DIV = 25;

            /// The sample byte at the middle of the screen.
            const int ADC_MIDDLE = 128;

            /// Samples of one channel in a capture.
            const int DEPTH = 3072;

            /// Bytes of one row of the screen in ScreenRow: 320 pixels of 2 bytes.
            const int ROW_BYTES = 640;

            /// The most bytes of the serial number.
            const int SERIAL_BYTES = 24;

            /// The most bytes of the firmware version.
            const int VERSION_BYTES = 20;

            /// A value of ZeroInterleave that the zero calibration did not measure.
            const short NOT_MEASURED = -32768;

            /// Points of one period of the Custom waveform of the generator: the wave table of the FPGA.
            const int GEN_TABLE = 512;

            /// The most places one Pointing shows.
            const int MAX_SPOTS = 16;

            /// The longest line of a Note or of a Pointing, in characters.
            const int MAX_TEXT = 200;

            /// The most notes of the journal the gateway keeps, the newest.
            const int MAX_NOTES = 200;

            /// The most consoles named in one Journal.
            const int MAX_PRESENT = 32;

            /// The most characters of the name of a recording.
            const int MAX_NAME = 64;

            /// The most recordings Recordings lists: the newest.
            const int MAX_LISTED = 256;

            /// The most columns of a RecordingView: two points each.
            const int MAX_COLUMNS = 4000;

            /// The most bytes of the packs of a window in RecordingData.
            const long MAX_WINDOW_BYTES = 16 * 1024 * 1024;

            public enum ChannelId
            {
                CH1, CH2,
            }

            public enum Coupling
            {
                DC, AC, GND,
            }

            public enum Probe
            {
                X1, X10, X100, X1000,
            }

            public enum TimeDiv
            {
                ns5, ns10, ns20, ns50, ns100, ns200, ns500,
                us1, us2, us5, us10, us20, us50, us100, us200, us500,
                ms1, ms2, ms5, ms10, ms20, ms50, ms100, ms200, ms500,
                s1, s2, s5, s10, s20, s50, s100, s200, s500,
            }

            /// What the area of the traces shows, and how the captures are taken for it.
            public enum View
            {
                YT, Roll, XY, FFT,
            }

            public enum Slope
            {
                Rising, Falling, Either,
            }

            public enum Sweep
            {
                Auto, Normal, Single,
            }

            /// The limit of the sample rate by the grade of the ADC: 250, 200, 142.9 or 76.9 MS/s with one channel.
            public enum RateLimit
            {
                Off, Grade100, Grade80, Grade40,
            }

            public enum Window
            {
                Rectangular, Hann, FlatTop,
            }

            /// The spectra averaged on the screen of the instrument.
            public enum Average
            {
                Off, Of4, Of16, Of64, MaxHold,
            }

            /// What the acquisition is doing.
            public enum Acquisition
            {
                Stopped,
                Waiting,     // running, no capture for a while
                Auto,        // the last capture was taken without a trigger
                Triggered,
                Roll,
                Calibrating,
                Searching,   // AutoSet runs
            }

            /// What the screen of the instrument shows.
            public enum Screen
            {
                Scope, Meter, Generator,
            }

            public enum Wave
            {
                Square, Ramp, Sine, Trapezoid,
                Custom, // the period of WaveTable
            }

            public enum MeterFunction
            {
                DcV, AcV, DcMv, Resistance, Continuity, Diode, Capacitance, DcA, AcA, DcMa, AcMa,
            }

            public enum MeterUnit
            {
                None, Volt, Ampere, Ohm, Farad, Hertz, Percent,
            }

            /// A key of the front panel, in the order of the key matrix.
            public enum Key
            {
                F4, F3, F2, F1, Menu, Awg, Dmm, Scope, Enter, Up, Left, Multi, Auto, Right, Down, Trig, RunStop, Time, Channel,
            }

            public enum Persistence
            {
                Off, Seconds1, Seconds5, Infinite,
            }

            public enum CursorMode
            {
                Off, Time, Voltage, Both,
            }

            /// What of a recording is drawn: a channel of the oscilloscope, or the readings of the multimeter.
            public enum Series
            {
                CH1, CH2, Meter,
            }

            /// One channel: send only the fields to change.
            public class Vertical
            {
                ChannelId                  channel;
                bool?                      on;             // one channel is always on
                Coupling?                  coupling;
                VoltsDiv?                  volts_div;      // at the input
                [MinMax(-100, 100)] sbyte? position;       // of 0 V above the middle of the screen, in sample steps
                Probe?                     probe;          // changes only how volts are told
                bool?                      bandwidth_limit; // 20 MHz
                bool?                      logic;           // the input is a logic line: its captures are bits, see Frame
                [MinMax(-100, 100)] sbyte? threshold;       // of a logic line, on the screen, in sample steps from the middle
            }

            /// Time base and acquisition. Send only the fields to change.
            public class Horizontal
            {
                TimeDiv?                    time_div;
                [MinMax(-225, 225)] short?  position;   // of the trigger right of the middle of the screen, in columns
                View?                       view;       // XY turns both channels on, FFT one off
                RateLimit?                  rate_limit;
                bool?                       interleave; // one channel alone sampled by both halves of the ADC below 1 us/div
            }

            /// Send only the fields to change.
            public class Trigger
            {
                ChannelId?                 source;
                Slope?                     slope;
                Sweep?                     sweep;
                [MinMax(-100, 100)] sbyte? level;   // on the screen, in sample steps from the middle
                bool?                      running; // false holds the capture
            }

            /// The spectrum on the screen of the instrument. Send only the fields to change.
            public class Spectrum
            {
                bool?                           log_frequency;
                Window?                         window;
                Average?                        average;
                [MinMax(-16000, 12000)] short?  reference_cdb;   // top of the grid, hundredths of a dBV
                [MinMax(2, 10)] byte?           db_per_division; // 10, 5 or 2
            }

            /**
                The signal generator of the D models, or the test signal of the C models, of which only the frequency and
                the duty cycle can be set. Send only the fields to change.
            */
            public class Generator
            {
                bool?                              on_screen;    // the screen of the generator, which stops the scope
                bool?                              output;
                Wave?                              wave;
                [MinMax(1, 25000000)] uint?        frequency_hz;
                [MinMax(0, 2500)] ushort?          amplitude_mv; // peak
                [MinMax(-2500, 2500)] short?       offset_mv;
                [MinMax(0, 100)] byte?             duty_percent;
                [MinMax(0, 100)] byte?             symmetry_percent;
                [MinMax(0, 100)] byte?             rise_percent;
                [MinMax(0, 100)] byte?             high_percent;
                [MinMax(0, 100)] byte?             fall_percent;
                bool?                              forced;       // take a C model for one with a generator, until power off
                bool?                              present;      // told by the Scope: there is a generator
            }

            /**
                The period of the Custom waveform: 0 the lowest point of the wave, 255 the highest; amplitude_mv and offset_mv
                of Generator scale it. The Scope keeps it until it is switched off, and tells it when it changes and in the
                answer to GetState.
            */
            public class WaveTable
            {
                [D(GEN_TABLE)] Binary[]? samples;
            }

            /// The multimeter. Send only the fields to change.
            public class Meter
            {
                bool?          on;       // the multimeter on the screen, which stops the scope
                MeterFunction? measure;
                bool?          hold;
                bool?          relative;
            }

            /// The screen of the instrument and what it shows on top. Send only the fields to change.
            public class Panel
            {
                [MinMax(1, 10)] byte?        backlight;     // tenths
                bool?                        sound;         // the key beep
                Persistence?                 persistence;
                CursorMode?                  cursor_mode;
                [MinMax(-150, 149)] short?   cursor_xa;     // columns right of the middle of the grid
                [MinMax(-150, 149)] short?   cursor_xb;
                [MinMax(-99, 100)] short?    cursor_ya;     // pixels above the middle, of channel keys_channel
                [MinMax(-99, 100)] short?    cursor_yb;
                ChannelId?                   keys_channel;  // the channel the keys act on, told by the Scope
                bool?                        remote;        // the screen is off: nothing is drawn for it; a key of the instrument returns it
            }

            /// What the instrument sends by itself. Send only the fields to change.
            /// While `frames`, `settings`, `state` or `meter` is on, the screen of the instrument is off ( Panel.remote ).
            public class Subscription
            {
                bool? frames;   // Frame of every channel of every capture
                bool? settings; // every settings group, when it changes
                bool? state;    // State, when it changes
                bool? meter;    // MeterReading, every reading
                bool? health;   // Health, when it changes
            }

            /// Reply to GetState; a subscriber to the settings gets it when it changes.
            public class Info
            {
                [D(VERSION_BYTES)] Binary[,] version;      // ASCII, as `git describe`
                [D(SERIAL_BYTES)] Binary[,]  serial;       // ASCII; empty: the calibration has none. "...-40", "...-70": MHz
                [D(8)] Binary[,]             fpga_version; // empty: the FPGA did not answer
                uint                         mcu_id;       // j_id of the stock firmware: 0x477, 0x7a3, 1, or other
                Reset                        reset;
                bool                         generator;    // the model has a signal generator

                enum Reset
                {
                    PowerOn, Pin, Software, Watchdog, LowPower, Unknown,
                }
            }

            /// Reply to GetState; sent as it changes to a subscriber.
            public class Health
            {
                ushort battery_mv;
                bool   external_power;
                bool   charging;
            }

            /// Reply to GetState; sent as it changes to a subscriber.
            public class State
            {
                Acquisition acquisition;
                Screen      screen;
            }

            /// One channel of a capture. The header CaptureNumber tells which capture; `channels` how many it has.
            public class Frame
            {
                ChannelId                      channel;
                [MinMax(0, 3)] byte            channels;         // bit 0: CH1, bit 1: CH2
                TimeDiv                        time_div;
                VoltsDiv                       volts_div;
                Probe                          probe;
                Coupling                       coupling;
                [MinMax(-100, 100)] sbyte      position;
                ulongJS                        sample_period_ps;
                short                          trigger_index;    // past the last sample in roll, negative if cut off
                [D(DEPTH)] Binary[,,]          samples;          // ADC bytes, the gain corrected
                [MinMax(1, 65535)] ushort?      lost;             // captures read before this one and not sent: the line was slower
                [MinMax(1, DEPTH)] ushort?     logic_samples;    // a logic line: `samples` holds this many, a bit each, the first in bit 0
            }

            /// What the zero calibration added for the interleaved sampling, tenths of a byte step: see CAL docs.
            public class ZeroInterleave
            {
                /// CH1 then CH2, at 250, 200, 142.9 and 76.9 MS/s, the even and the odd samples; NOT_MEASURED.
                [D(16)] short[] tenths;
            }

            /// Reply to MeterReading requests; every reading to a subscriber.
            public class MeterReading
            {
                uint          sequence;  // of the reading
                uint          time_ms;   // of the reading after power on; 0: no reading
                MeterFunction measure;
                Status        status;
                short         digits;    // the four digits of the meter with sign, without the point
                [MinMax(0, 7)] byte decimals;
                [MinMax(-9, 6)] sbyte prefix;    // power of ten of the unit: -9, -6, -3, 0, 3, 6
                MeterUnit     unit;
                bool          ac;
                bool          dc;
                bool          auto_range;
                bool          low_battery;
                bool          hold;
                bool          relative;
                Statistics?   statistics;

                enum Status
                {
                    Ok, NoData, Overload, NoNumber,
                }

                /// Of the readings since the start or ResetStatistics, in units of 10^exponent of V, A, ohm or F.
                public class Statistics
                {
                    uint  count;
                    int   min;
                    int   max;
                    longJS mean;
                    [MinMax(-15, 6)] sbyte exponent; // a mean of capacitance goes down to 10^-15 F
                }
            }

            /// Reply to ReadScreen: one row of the screen, 240 of them from the top, RGB565 little-endian.
            public class ScreenRow
            {
                [MinMax(0, 239)] byte row;
                [D(ROW_BYTES)] Binary[,,] pixels;
            }

            /// Reply to GetDiagnostics.
            public class Diagnostics
            {
                [MinMax(0, 1_048_575)] uint stack_unused;    // bytes of RAM never used
                [MinMax(0, 1_048_575)] uint heap_free;       // bytes of the heap free now
                [MinMax(0, 1_048_575)] uint heap_low;        // the least it was
                uint           transfers;       // reads of the FPGA
                uint           unanswered;
                uint           failed;
                uint           captures;
                uint           dropped;
                uint           skipped;
                uint           unheard;
                uint           usb_resets;
                [D(4)] uint[]  page_sequence;   // the flash pages of the settings and calibration; 0 blank, max foreign
                [D(4)] ushort[] page_used;      // bytes
            }

            /// A command without another reply ended well.
            public class Done
            {
                Action action;

                enum Action
                {
                    AutoSet, ForceTrigger, ZeroCalibrate, ZeroClear, ResetSettings, PressKey, ResetStatistics,
                }
            }

            /// A command, or a field of a settings group, was not done.
            public class Problem
            {
                Code code;

                enum Code
                {
                    Conflict,   // not with what is set otherwise
                    OutOfRange,
                    NoData,     // no capture or no reading yet
                    NoGenerator,
                    ZeroFailed, // an input was not at 0 V
                    NoSignal,   // AutoSet found none
                    Busy,       // another command runs
                    NoSuchFile,   // told by a gateway: no such recording
                    DriveError,   // told by a gateway: the recording cannot be written
                    NoInstrument, // told by a gateway that has no instrument: it gives its recordings only
                }
            }

            /// Zero calibration of the channels that are on, inputs at 0 V. About half a minute.
            public class ZeroCalibrate { }

            /// Drop what the zero calibration found.
            public class ZeroClear { }

            /// Ask for ZeroInterleave.
            public class ReadZeroInterleave { }

            /// Press a key of the front panel and release it after hold_ms.
            public class PressKey
            {
                Key                        key;
                [MinMax(0, 10000)] ushort  hold_ms;
            }

            /// Ask for Diagnostics.
            public class GetDiagnostics { }
        }

        /// The number of the first sample of a chunk: of the stream, lost ones too, or of a frame. The DSO5012H counts the
        /// bytes of the frame's data.
        class SampleIndex : HeaderFor<(STM32F103.Samples, LostSamples, STM32F103.Logic, STM32G474.Samples, STM32G474.Logic, DSO5012H.Samples, DSO510.Samples, DSO150.Samples)>
        {
            uint first_index;
        }

        /// The frequency the generator really makes, millihertz: the answer to a generator setting.
        class ActualFrequency : HeaderFor<(STM32F103.Generator, STM32G474.Square, STM32G474.Wave, ZT703S.Generator, DSO150.Generator, FNIRSI1013D.Generator)>
        {
            [MinMax(0, 1_000_000_000_000)] ulong actual_mhz;
        }

        /// The frequency the generator really makes, millihertz, where it is kept in 32 bits.
        class ActualFrequency32 : HeaderFor<(DSO510.Generator, FNIRSI2C53T.Generator)>
        {
            uint actual_mhz32;
        }

        /// Which file of the instrument is meant.
        class FileNumber : HeaderFor<(ListCaptures, ReadCapture, DeleteCapture, CaptureData, DSO510.Done, FNIRSI2C23T.Done)>
        {
            ushort file_number;
        }

        /// The checksum of the image that is sent.
        class ImageCrc : HeaderFor<(DSO510.UpdateFirmware, DSO510.UpdatePage, FNIRSI1013D.UpdateFirmware, FNIRSI2C23T.UpdateFirmware)>
        {
            uint crc32;
        }

        /// The number of the frame, the same for all its parts: every channel of it, its samples. It tells a viewer what a
        /// pack belongs to before the pack is read.
        class CaptureNumber : HeaderFor<(STM32F103.Frame, STM32G474.Frame, DSO150.Frame, DSOTC3.Frame, FNIRSI2C23T.Frame, FNIRSI1013D.Frame, ZT703S.Capture, ZT703S.Samples, Hantek2xx2.Frame)>
        {
            uint capture_sequence;
        }

        /// The place of a Samples pack in its capture.
        public class SamplesPosition : HeaderFor<ZT703S.Samples>
        {
            uint chunk_first_index; // of codes[0] in the record of the channel
            [MinMax(0, 1)] byte channel;     // ChannelId
        }

        /// The place of a CaptureData pack in its file.
        public class CapturePosition : HeaderFor<ZT703S.CaptureData>
        {
            uint file_offset;
            uint file_bytes; // of the whole file
        }

        /// The place of a ScreenImage pack in the image.
        public class ImagePosition : HeaderFor<ZT703S.ScreenImage>
        {
            uint offset;
            uint total;
        }

        /// CRC-32 ( IEEE ) of a firmware image and the slot it goes to, ahead of the bytes themselves.
        public class ImageCheck : HeaderFor<FNIRSI2C53T.UpdateFirmware>
        {
            uint slot_crc32;
            [MinMax(0, 1)] byte slot; // of Slot
        }

        /**
            OWON VDS3102: two inputs, 1 GS/s, no screen and no keys, USB and LAN.
            A settings pack goes both ways: send only the fields to change.
            Nothing is acknowledged on the busy paths: settings ( a knob turned by the hand sends them many times a second )
            and captures. The instrument answers a setting only when it did not take it as sent - with the group as it is now,
            or with Problem. Done answers the rare orders, those that take time or leave nothing to see: GetState ( after the
            last group, so that all of it has come ), AutoSet ( when the instrument has finished ), self calibration, the factory
            restore, storing to the flash, the end of a record memory read and of a copy of the flash. Captures are pushed to a
            subscriber without a request for each. CounterReading goes when the frequency changed, and only for an input the
            trigger has fired on: the counter counts crossings of the middle of its signal.
            <see cref = 'InC'/>
        */
        struct VDS3102 : Host
        {
            /// Codes of a sample in one vertical division; 0 is the middle of the screen.
            const int CODES_PER_DIV = 25;
            /// Screen columns in one horizontal division.
            const int COLUMNS_PER_DIV = 50;
            const int TIMEBASES = 33;
            /// Samples of one channel in one MemoryData.
            const int MEMORY_CHUNK = 4096;
            /// Entries of one calibration table, at most.
            const int CAL_ENTRIES = 256;
            const int MAX_SCRIPT = 16384;
            const int FLASH_BYTES = 4 * 1024 * 1024;
            const int NETWORK_PORT = 3000;
            const int KEY_BYTES = 32;
            const int FINGERPRINT_BYTES = 16;
            const int MAX_ZOOM_SPANS = 4;
            /// Samples of one channel in a Zoom, at most.
            const int ZOOM_SAMPLES = 2000;
            const int MASK_COLUMNS = 500;
            /// The cable and the viewers of the LAN at the same time.
            const int MAX_CLIENTS = 5;

            public enum Range { mV2, mV5, mV10, mV20, mV50, mV100, mV200, mV500, V1, V2, V5, }          // F03

            public enum Depth { K1, K10, K100, M1, M10, }                                             // F12

            public enum Averages { X4, X16, X64, X128, }                                              // F11

            public enum TriggerSource { CH1, CH2, External, }                                         // F14, F15

            public enum TriggerKind { Edge, Video, Slope, Pulse, }                                    // F16

            /// The first three are of a positive pulse or a rising slope, the last three of a negative or falling one.
            public enum TimeCondition
            {
                PositiveLonger, PositiveEqual, PositiveShorter, NegativeLonger, NegativeEqual, NegativeShorter,
            }

            public enum VideoStandard { NTSC, PAL, SECAM, }                                           // F26

            public enum VideoSync { Line, Field, OddField, EvenField, LineNumber, }                   // F27, F28

            public enum TriggerState { Auto, Ready, Triggered, Scan, Stopped, Reconfigure, Calibrating, }

            public enum SpectrumSource { Off, CH1, CH2, Both, }                                       // F29

            public enum SyncOutput { TriggerInput, TriggerOutput, PassFail, }                         // F30

            public enum AdcClock { MHz800, GHz1, }

            // ----------------------------------------------------------------------------------------------- settings

            /// An input: which one, then only the fields to change.
            public class Vertical
            {
                TwoChannels                        channel;
                bool?                              on;              // F01
                Coupling?                          coupling;        // F02
                Range?                             volts_div;           // F03
                // F04: place of 0 V, codes above the middle of the screen. The offset DAC reaches less than this on the coarse
                // ranges ( some +-290 codes on 100 mV and 5 V a division ): the instrument answers with what it has taken
                [MinMax(-12500, 12500)] short?     zero;
                bool?                              invert;          // F05
                bool?                              bandwidth_limit; // F06: 20 MHz
            }

            public class Horizontal
            {
                [MinMax(0, TIMEBASES - 1)] byte?           time_base; // F07: place in PS_PER_DIV of the viewer
                // F08: screen columns; 0 - the trigger in the middle of the screen, more - left of it: the record shows what
                // came later
                [MinMax(-150_000_000, 1_500_000_000)] int? position;
                BasicAcquire?                              acquire;   // F09, F10, F11
                Averages?                                  averages;
                Depth?                                     depth;     // F12
                /**
                    The instrument sends every record it takes. Records that come faster than the link carries them become one
                    capture, their envelope: the lowest and the highest of each instant, so that what they held is still seen.
                    Without it they are lost. Triggered time bases only, not the averaging and spectrum modes.
                */
                bool?                                      envelope;
            }

            /// Seconds in steps of 100 ns: the unit the instrument counts a holdoff in.
            class HoldoffSeconds { [Decimal(10, 7)] decimal TYPEDEF; }

            /// Seconds in steps of 10 ns: the unit the instrument counts the times of the pulse and slope triggers in.
            class Seconds { [Decimal(10, 8)] decimal TYPEDEF; }

            /**
                What the trigger is and what all its kinds have in common; the numbers of each kind are in its own pack.
                `channel`: whose kind, mode and holdoff, it matters when the trigger is alternate - the instrument then sends
                one for each input.
                The instrument keeps one mode and one holdoff for an input whatever the kind, and one hysteresis and one
                tolerance for the whole instrument.
                Beside these kinds there are three the factory firmware did not have, each switched by `on` in its own pack:
                RuntTrigger, WindowTrigger, DropoutTrigger. The instrument's software qualifies them on the records the trigger
                block takes: a single source only ( refused when alternate or external ), one at a time, always as in the normal
                mode, not saved with the settings; `kind` keeps the last of its four and setting it switches them off. What
                happens while a record is being read is not seen.
            */
            public class Trigger
            {
                TwoChannels                channel;
                bool?                      alternate;  // F13: the two inputs in turn, each with its own kind and numbers
                TriggerSource?             source;     // F14, F15: not when alternate
                TriggerKind?               kind;       // F16
                /**
                    F17. How far the signal must go to the other side of the level before a crossing counts, in codes: the
                    noise reject. The factory firmware keeps 14 and has no control of it; with 14 a signal of less than about
                    a division does not trigger at its middle. Smaller: small signals trigger, noise triggers too.
                */
                [MinMax(1, 60)] byte?      hysteresis;
                BasicTriggerMode?          mode;       // F18: of a single source; alternate triggering is always auto
                HoldoffSeconds?            holdoff;    // F19
                [MinMax(1, 50)] byte?      tolerance;  // percent of a time taken as equal to it; 5 from the factory
            }

            /// `channel`: whose copy, it matters when the trigger is alternate. The same in the three packs below.
            public class EdgeTrigger
            {
                TwoChannels                          channel;
                Edge?                                slope;       // F20
                // F21: in codes as the samples have them: 0 is the middle of the screen, not the zero of the input. The level
                // keeps its codes when the zero moves: whoever wants the same volts sends the level with the zero
                [MinMax(-125, 125)] sbyte?           level;
            }

            public class PulseTrigger
            {
                TwoChannels                          channel;
                TimeCondition?                       condition;   // F22
                Seconds?                             width;
                [MinMax(-125, 125)] sbyte?           level;
            }

            public class SlopeTrigger
            {
                TwoChannels                          channel;
                TimeCondition?                       condition;   // F23
                Seconds?                             time;        // from one threshold to the other
                [MinMax(-125, 125)] sbyte?           upper;       // F24
                [MinMax(-125, 125)] sbyte?           lower;       // F25
            }

            public class VideoTrigger
            {
                TwoChannels                          channel;
                VideoStandard?                       standard;    // F26
                VideoSync?                           sync;        // F27
                [MinMax(1, 625)] ushort?             line;        // F28: NTSC 525, PAL and SECAM 625
            }

            /**
                Finer values and less noise: every instant of a capture is the mean of the readings the record holds for it,
                sent as numbers of 16 bits ( Block.divisor 256 ). It takes a record with four readings or more in a screen
                column ( a deeper `Horizontal.depth` ), a triggered time base, not peak detect and not the spectrum mode;
                otherwise the captures are the usual ones.
            */
            public class HighResolution
            {
                bool?                                on;
            }

            /// A pulse that crosses one threshold and comes back without reaching the other. Codes as in EdgeTrigger.level.
            public class RuntTrigger
            {
                bool?                                on;          // this trigger in place of `Trigger.kind`
                Edge?                                polarity;    // Rising: upwards from below lower; Falling: down from above upper
                [MinMax(-125, 125)] sbyte?           upper;
                [MinMax(-125, 125)] sbyte?           lower;
            }

            /// The signal leaves the band between the thresholds, or comes into it.
            public class WindowTrigger
            {
                bool?                                on;          // this trigger in place of `Trigger.kind`
                bool?                                enter;       // false: on leaving the band
                [MinMax(-125, 125)] sbyte?           upper;
                [MinMax(-125, 125)] sbyte?           lower;
            }

            /**
                The signal stays on one side of the level for `time` or longer: the trigger is at its return, or, when it does not
                come back, `time` after the last crossing on a screen at least that long.
            */
            public class DropoutTrigger
            {
                bool?                                on;          // this trigger in place of `Trigger.kind`
                bool?                                stuck_high;  // false: stuck below the level
                Seconds?                             time;
                [MinMax(-125, 125)] sbyte?           level;
            }

            /// The hardware spectrum mode: the viewer computes the spectrum, the instrument changes how it samples.
            public class Spectrum
            {
                SpectrumSource? source; // F29
            }

            public class Outputs
            {
                SyncOutput? sync;      // F30: an output is refused while the connector is the input of the trigger
                bool?       pass_fail; // F31: the verdict the viewer drives on the connector
            }

            /// F32, F33, F41, and what the factory firmware did not have: DHCP and the viewer page served by the instrument
            /// itself. Kept in the instrument; a new address, mask, gateway, port or dhcp is taken after a restart, web at once.
            public class Network
            {
                bool?                      enabled;  // the stock firmware ignores it; ours honours it
                bool?                      dhcp;     // the address from the DHCP server; the stored one while none answers
                uint?                      address;  // the stored address, IPv4, the first octet in the high byte
                uint?                      mask;
                uint?                      gateway;
                [MinMax(1, 65535)] ushort? port;
                bool?                      web;      // the viewer page and a WebSocket to it on port 80
                uint?                      current_address; // from the instrument: what is in effect, 0 while the server is asked
                uint?                      current_mask;    // from the instrument
                uint?                      current_gateway; // from the instrument
                AddressOrigin?             origin;          // from the instrument
                bool?                      link;            // from the instrument: the cable is in and the other side answers
                [D(+32)] string?           hostname;        // from the instrument: found as <hostname>.local
                [D(+31)] string?           name;            // the owner's name for this instrument, shown in network lists after its own; "" removes it
                uint?                      web_page_bytes;  // from the instrument: the stored viewer page, 0 if there is none
                [D(6)] Binary[]?           mac;
            }

            /// Fallback: DHCP is chosen, no server answers, the stored address is used.
            public enum AddressOrigin { None, Static, Dhcp, Fallback, }

            // --------------------------------------------------------------------------------- update of the instrument

            public enum FlashTarget { Firmware, ViewerPage, }

            /**
                Replaces the firmware or the stored viewer page. The image is collected in memory, checked whole (length and
                CRC-32) and only then written over the old one and read back; the boot loader is never touched, so a failed update
                is repaired over USB. UpdateBegin, the image in UpdateData packs in order, UpdateWrite. Over the LAN only with
                encryption keys set. Answered with Problem when something is refused, with Done after UpdateWrite.
            */
            public class UpdateBegin
            {
                FlashTarget                  target;
                [MinMax(1, FLASH_BYTES)] uint length;
                uint                         crc32; // CRC-32 (IEEE 802.3) of the image
            }

            public class UpdateData
            {
                [MinMax(0, FLASH_BYTES)] uint offset;
                [D(MEMORY_CHUNK)] Binary[,,]  data;
            }

            /// Check and write; the Done comes when the flash has been written and read back.
            public class UpdateWrite { }

            /// F34, F35, and the state of the trigger: sent to a subscriber when it changes, not as an answer.
            public class Acquisition
            {
                bool?         running;
                TriggerState? state;  // from the instrument
            }

            /// F36 is AutoSet, F37 is ForceTrigger, F40 is Restart; F39 ( cancel ) does nothing in the stock firmware; F62, the
            /// way into the boot loader, is Restart too: the loader takes its USB command in the first seconds after it.
            /// F42 is Capture.

            /// F38: put the trigger level in the middle of the signal.
            public class LevelToMiddle { }

            /// What the instrument sends by itself: a capture and the state go without a request. Send only the fields to change.
            public class Subscription
            {
                bool? captures; // Capture and CounterReading of every new frame
                bool? settings; // a settings group when it changes
                bool? state;    // Acquisition when it changes
            }

            /// F44.
            public class Info
            {
                [D(+32)] string               serial;
                [D(+32)] string               hardware;
                [D(+32)] string               firmware;
                [MinMax(0, 4095)] ushort      languages; // bit: Chinese, Traditional, English, French, Spanish, Russian, German, Polish, Portuguese, Italian, Japanese, Korean
                byte                          oem_logo;
            }

            // ------------------------------------------------------------------------------------------ record memory

            /// F43. Only while stopped; answered with MemoryStart and MemoryData for each channel, then Done. All that
            /// MemoryStart tells is as it was when the record was taken, whatever has been set since.
            public class ReadMemory
            {
                bool ch1;
                bool ch2;
                [MinMax(0, 10_000_000)] uint? offset; // the first sample; absent: from the start
                [MinMax(0, 10_000_000)] uint? length; // absent: to the end
            }

            public class MemoryStart
            {
                TwoChannels                          channel;
                [MinMax(0, 10_000_000)] uint         samples;
                uint                                 tick_hz;
                uint                                 period;     // ticks from a sample to the next
                longJS                               start;      // ticks from the trigger to the first sample
                uint                                 nv_per_code;
                int                                  zero_q8;    // the code of 0 V, in 1/256
                float?                               frequency_hz;
                bool                                 pairs;      // peak detect: the samples are (lowest, highest) pairs
            }

            public class MemoryData
            {
                [MinMax(0, 10_000_000)] uint         offset;
                [D(MEMORY_CHUNK)] Binary[,,]         codes;      // signed
            }

            // ----------------------------------------------------------------------------- self calibration and factory

            /// F45. Answered with SelfCalibrationProgress while it runs, then Done; Problem when the inputs carry a signal or
            /// mains pickup (the calibration is left as it was).
            public class SelfCalibrate { }

            public class SelfCalibrationProgress // F46
            {
                [MinMax(0, 31)] byte step;
                [MinMax(0, 31)] byte steps;
            }

            /// F47, F48: the factory calibration back from the flash. Answered with Done when ready.
            public class RestoreFactoryCalibration { }

            // Factory adjustment, F50..F59. It changes the calibration: the viewer shows it apart and asks before it sends.

            public class OffsetDac                                                 // F50
            {
                bool                      zero_code; // false: the step of the DAC
                AdcClock                  clock;     // of the table: the offsets are taken from that of 800 MHz
                TwoChannels               channel;
                Range                     volts_div;
                uint                      value;
            }

            public class TriggerShift { TwoChannels channel; uint multiple; }      // F51

            public class FullScale                                                 // F52
            {
                Table              table;
                AdcClock           clock;
                [MinMax(0, 10)] byte index; // the number of the table entry: a range for OneChannelByRange
                uint               value;

                enum Table { ByWhich, OneChannelByRange, TwoChannels, OneChannel, }
            }

            public class FineGain                                                  // F53
            {
                [MinMax(0, 3)] byte mode;
                [MinMax(0, 7)] byte branch;
                Range               volts_div;
                sbyte               value;
            }

            public class CoarseGain                                                // F54
            {
                bool        one_channel;
                TwoChannels channel;
                Range       volts_div;
                uint        value;
            }

            public class TriggerValue { TwoChannels channel; Edge edge; uint value; } // F55

            public class NextAdcPhase { }                                          // F56

            public class BoardIdentity                                             // F57
            {
                [D(+32)] string? hardware;
                [D(+32)] string? serial;
            }

            public class StoreCalibration                                          // F58
            {
                bool factory; // false: with the settings; true: as the factory script, then a restart
            }

            public class ReadCalibration { }                                       // F59: answered with CalibrationTables

            /**
                F59: the tables as the instrument keeps them, the pack points into them.
                step_dual, zero_dual, gain_dual: [clock][set][range], 2 x 6 x 11 = 132 entries; CH1 is set 0, CH2 set 1.
                gain_single: clock * 44 + channel * 11 + range, 79 entries.
                full_scales: 2ch, 1ch, 1ch of CH2, 4ch, each for the two clocks. full_scales_one_channel: [clock][range].
            */
            public class CalibrationTables
            {
                [D(CAL_ENTRIES)] uint[,,]  step_dual;
                [D(CAL_ENTRIES)] uint[,,]  zero_dual;
                [D(CAL_ENTRIES)] uint[,,]  gain_dual;
                [D(CAL_ENTRIES)] uint[,,]  gain_single;
                [D(CAL_ENTRIES)] uint[,,]  full_scales;
                [D(CAL_ENTRIES)] uint[,,]  full_scales_one_channel;
            }

            /// F60: ask for the calibration script; the answer is CalibrationScript. A CalibrationScript sent to the
            /// instrument is written as its factory calibration: Done, then a restart.
            public class ReadCalibrationScript { }

            public class CalibrationScript
            {
                [D(MAX_SCRIPT)] Binary[,,] text;
            }

            /// F61: calibration against the factory bench. The instrument asks for signals with BenchRequest.
            public class BenchCalibration
            {
                Step step;

                enum Step { Start, Next, Confirm, Reject, Abort, }
            }

            public class BenchRequest
            {
                Item   item;
                float? value;

                enum Item { Wave, Frequency, Amplitude, Offset, Output, Buzzing, Done, }
            }

            /// A copy of the flash memory ( 4 MB: loader, firmware, FPGA, factory files, settings ), answered with FlashData
            /// and Done. The stock firmware has nothing like it: without it a copy needs the case opened.
            public class ReadFlash
            {
                [MinMax(0, FLASH_BYTES)] uint offset;
                [MinMax(0, FLASH_BYTES)] uint length;
            }

            public class FlashData
            {
                [MinMax(0, FLASH_BYTES)] uint offset;
                [D(MEMORY_CHUNK)] Binary[,,]  data;
            }

            // ------------------------------------------------------------------------- the encryption of the LAN link

            /// Open - in the clear; Encrypted - Noise_KK with the keys of the instrument; Closed - the key store is damaged.
            public enum LanSecurity { Open, Encrypted, Closed, }

            /// How the LAN link is protected. Sent for GetState and after a change of the keys.
            public class Security
            {
                LanSecurity                        lan;
                bool                               over_cable;  // this session is the USB cable
                bool                               lan_keys;    // the keys were made over an open LAN link: no updates over the
                                                                // LAN until keys are made over the USB cable
                [D(FINGERPRINT_BYTES)] Binary[]?   device;      // SHA-256 of the public keys, its first bytes;
                [D(FINGERPRINT_BYTES)] Binary[]?   viewer;      // absent: there are no keys
            }

            /**
                New keys for an encrypted LAN link, the first step: the public key of the viewer that may come in. The instrument
                makes its own pair from hardware noise and answers PairOffer; nothing changes until PairCommit. No secret crosses
                the link. Taken over the USB cable, over an open LAN link and inside an encrypted session.
            */
            public class PairKeys
            {
                [D(KEY_BYTES)] Binary[]  viewer_public;      // X25519
            }

            /// The public key of the pair the instrument offers: the viewer keeps it, then says PairCommit.
            public class PairOffer
            {
                [D(KEY_BYTES)] Binary[]  instrument_public;  // X25519
            }

            /**
                The second step: the pair offered to this session, named by its public key, becomes the keys of the instrument.
                Answered with the new Security, then Done (or Problem); then the LAN clients start over under the new keys.
            */
            public class PairCommit
            {
                [D(KEY_BYTES)] Binary[]  instrument_public;
            }

            /// Removes the keys: the LAN link is open again. Over the USB cable or inside an encrypted session.
            public class ClearKeys { }

            // --------------------------------------------------------------------------------- zoom, history, mask, generator

            /// A span of time on the screen, in picoseconds from the trigger.
            public class ZoomSpan
            {
                longJS                                      start;
                [MinMax(1, 2_000_000_000_000_000)] longJS   length;
            }

            /**
                The spans a viewer magnifies, its own: with every capture it then gets the samples of each of them at the rate of
                the record, finer than a capture, which is about a thousand columns of the whole screen. A deeper memory makes
                the record finer. The list replaces the one before; an empty one ends it. Kept while the connection lasts.
            */
            public class ZoomSpans
            {
                [D(MAX_ZOOM_SPANS)] ZoomSpan[,,] spans;
            }

            /**
                The samples of one span of the record whose Capture has the same number: at most ZOOM_SAMPLES a channel; when
                the span holds more, the lowest and the highest of equal parts of it ( Min and Max slots ). What of the span lies
                outside the record is not there. With several viewers asking, their records take turns.
            */
            public class Zoom
            {
                uint                          record;
                byte                          span;       // its place in ZoomSpans
                [D(2)] Block[,,]              blocks;     // one per channel, as in Capture
            }

            /**
                The last captures, kept in the memory of the instrument, to look back at what has passed: every record is kept,
                also those the link had no room for. Switching it off forgets them; so do a restart and a firmware update.
            */
            public class History
            {
                bool? on;
                uint? records;    // from the instrument: how many are kept
            }

            /// The capture `back` records before the newest one kept ( 0: the newest ): HistoryEntry, its Capture, then Done.
            public class ReadHistory
            {
                uint back;
            }

            public class HistoryEntry
            {
                uint back;
                uint record;      // as in its Capture
                uint age_ms;      // older than the newest one kept by this
            }

            /**
                The limits of one channel for the mask test: the lowest and the highest code a record may show ( as it is shown:
                inverted, if set ) in each of MASK_COLUMNS columns across the screen. Empty lists: the channel is not tested.
                Kept in the memory of the instrument until a restart.
            */
            public class Mask
            {
                TwoChannels                        channel;
                [D(MASK_COLUMNS)] Binary[,,]       low;     // signed
                [D(MASK_COLUMNS)] Binary[,,]       high;    // signed
            }

            /**
                Mask test: every record is compared with the masks. With Outputs.sync = PassFail the connector shows the verdict
                ( high: passed ). The counts begin anew when the test is switched on or a mask is set.
            */
            public class MaskTest
            {
                bool? on;
                bool? stop_on_fail;
                uint? tested;     // from the instrument
                uint? failed;     // from the instrument
            }

            /**
                A square or pulse signal on the synchronization connector, 3.3 V, made by the processor ( its edges are a
                microsecond or so late at times ). Outputs.sync must be PassFail; it takes the connector from the mask test.
            */
            public class Generator
            {
                bool?                                  on;
                [MinMax(20, 10_000_000)] uint?         period_us;
                [MinMax(5, 10_000_000)] uint?          high_us;
            }

            // --------------------------------------------------------------------------------------- who is connected

            public enum LinkKind { USB, TCP, Web, }

            /// One line held to the instrument.
            public class Client
            {
                LinkKind kind;
                uint     address;   // IPv4, the first octet in the high byte; 0: the USB cable
                ushort   port;
                uint     seconds;   // connected for so long
                bool     encrypted; // through the encrypted link
                bool     you;       // the one this is sent to
            }

            /**
                Who holds a line to the instrument: told on GetState and, to those subscribed to settings, when one comes or goes.
                The instrument has no knobs, so a setting that changes by itself was changed by one of these.
            */
            public class Clients
            {
                [D(MAX_CLIENTS)] Client[,,] list;
                /** A client has changed a setting since the instrument started: a viewer that comes takes what stands, it does
                    not put a panel of its own over it. */
                bool set_since_start;
            }

            /**
                A gateway of the instrument and the computer it runs on. A gateway tells the instrument the addresses of its
                computer and the port of its page; the instrument keeps them while that gateway is connected. A web page of
                the instrument sends one with neither, and is answered with the port if its own address is one of a
                gateway's - the two are then on one computer - and with none if not; it is told again when that changes. The
                page of that gateway is where the access for an AI is set up, so the page of the instrument can offer it.
                Of firmware 1.2 on: a pack unknown to a side breaks its stream, so the gateway sends it only to a firmware
                that new, and the instrument only to a viewer that has sent it one.
            */
            public class GatewayAt
            {
                [D(8)] uint[,,] addresses;              // IPv4, the first octet in the high byte
                [MinMax(1, 65535)] ushort? port;        // of the gateway's page, on the loopback of its computer
            }
        }

        /// USB ( bulk endpoints ) or TCP, between the instrument and a console.
        [SendQueue(8)]
        interface VDS3102Link : Connects<VDS3102, Viewer>
        {
            /**
                What a Done or a Problem answers: the id of the pack that asked for it, as it goes on the wire. A viewer can
                then tell the end of a flash read from the end of a self calibration, and which setting was refused.
            */
            class Answered : HeaderFor<(Done, Problem)> { public ushort request; }

            [l____________<(VDS3102.Info, VDS3102.Vertical, VDS3102.Horizontal, VDS3102.Trigger, VDS3102.EdgeTrigger, VDS3102.PulseTrigger, VDS3102.SlopeTrigger, VDS3102.VideoTrigger, VDS3102.RuntTrigger, VDS3102.WindowTrigger, VDS3102.DropoutTrigger, VDS3102.HighResolution, VDS3102.Spectrum, VDS3102.Outputs, VDS3102.Network, VDS3102.Acquisition, VDS3102.Subscription, Capture, CounterReading, VDS3102.MemoryStart, VDS3102.MemoryData, VDS3102.SelfCalibrationProgress, VDS3102.CalibrationTables, VDS3102.CalibrationScript, VDS3102.BenchRequest, VDS3102.FlashData, VDS3102.Security, VDS3102.PairOffer, Done, Problem, VDS3102.Zoom, VDS3102.History, VDS3102.HistoryEntry, VDS3102.MaskTest, VDS3102.Generator, VDS3102.Clients, VDS3102.GatewayAt)>/*Ā*/]
            [____________r<(GetState, AutoSet, ForceTrigger, SaveSettings, Restart, VDS3102.LevelToMiddle, VDS3102.Vertical, VDS3102.Horizontal, VDS3102.Trigger, VDS3102.EdgeTrigger, VDS3102.PulseTrigger, VDS3102.SlopeTrigger, VDS3102.VideoTrigger, VDS3102.RuntTrigger, VDS3102.WindowTrigger, VDS3102.DropoutTrigger, VDS3102.HighResolution, VDS3102.Spectrum, VDS3102.Outputs, VDS3102.Network, VDS3102.Acquisition, VDS3102.Subscription, VDS3102.ReadMemory, VDS3102.SelfCalibrate, VDS3102.RestoreFactoryCalibration, VDS3102.OffsetDac, VDS3102.TriggerShift, VDS3102.FullScale, VDS3102.FineGain, VDS3102.CoarseGain, VDS3102.TriggerValue, VDS3102.NextAdcPhase, VDS3102.BoardIdentity, VDS3102.StoreCalibration, VDS3102.ReadCalibration, VDS3102.ReadCalibrationScript, VDS3102.BenchCalibration, VDS3102.CalibrationScript, VDS3102.ReadFlash, VDS3102.UpdateBegin, VDS3102.UpdateData, VDS3102.UpdateWrite, VDS3102.PairKeys, VDS3102.PairCommit, VDS3102.ClearKeys, VDS3102.ZoomSpans, VDS3102.History, VDS3102.ReadHistory, VDS3102.Mask, VDS3102.MaskTest, VDS3102.Generator, VDS3102.GatewayAt)>/*ÿ*/]
            struct Start { }
        }

        /// One port of the viewer for every instrument. An instrument opens a session with one byte, the MUX_ID of its link,
        /// and the viewer takes the connection of that link: it knows which instrument is there before the first pack.
        interface ViewerPort : Multiplex<(STM32F103Link, STM32G474Link, STM32G431Link, ZT703SLink, DSO5012HLink, DSO510Link,
            DSOTC3Link, DSO150Link, FNIRSI1013DLink, FNIRSI2C23TLink, FNIRSI2C53TLink, Hantek2xx2Link, VDS3102Link)> { }

        /// The cable of the instrument: between it and a console of the same computer.
        [SendQueue(8)]
        interface STM32F103Link : Connects<STM32F103, Viewer>
        {
            [l____________<(STM32F103.Info, STM32F103.Frame, STM32F103.StreamScale, STM32F103.Samples, STM32F103.Logic, LostSamples, Done, STM32F103.Problem, STM32F103.Horizontal, STM32F103.Vertical, STM32F103.Trigger, STM32F103.Generator, STM32F103.Subscription, STM32F103.Calibration)>/*Ā*/]
            [____________r<(GetState, ForceTrigger, Restart, STM32F103.Horizontal, STM32F103.Vertical, STM32F103.Trigger, STM32F103.Generator, STM32F103.Subscription, STM32F103.Calibration)>/*ÿ*/]
            struct Start { }
        }

        /// The USB interface of the instrument, between it and a console of the same computer.
        [SendQueue(8)]
        interface STM32G474Link : Connects<STM32G474, Viewer>
        {
            [l____________<(STM32G474.Info, STM32G474.Frame, STM32G474.StreamScale, STM32G474.Samples, STM32G474.Logic, LostSamples, Done, STM32G474.Problem, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*Ā*/]
            [____________r<(GetState, ForceTrigger, Restart, STM32G474.Bootloader, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.WaveTable, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*ÿ*/]
            struct Start { }
        }

        /// The stream of the instrument ( USB serial port or the ESP32 module ), after SYSTem:ADHoc.
        [SendQueue(16)]
        interface ZT703SLink : Connects<ZT703S, Viewer>
        {
            [l____________<(ZT703S.Info, ZT703S.State, ZT703S.Health, ZT703S.Capture, ZT703S.Samples, ZT703S.MeterReading, ZT703S.CounterReading, ZT703S.Output, ZT703S.ScreenImage, ZT703S.Result, ZT703S.Crash, ZT703S.Zeroing, ZT703S.Captures, ZT703S.CaptureData, ZT703S.Channel, ZT703S.Horizontal, ZT703S.Trigger, ZT703S.Mode, ZT703S.MeterSettings, ZT703S.Generator, ZT703S.Subscription, ZT703S.Logic, ZT703S.Panel)>/*Ā*/]
            [____________r<(GetState, ZT703S.Run, Stop, ZT703S.Single, Force, ZT703S.AutoSetup, ResetStatistics, ZT703S.PressKey, ReadScreen, ZT703S.ArbitraryTable, ZT703S.ZeroScope, ZT703S.CancelZero, SaveCapture, ZT703S.ListCaptures, ZT703S.ReadCapture, ZT703S.DeleteCapture, ZT703S.Channel, ZT703S.Horizontal, ZT703S.Trigger, ZT703S.Mode, ZT703S.MeterSettings, ZT703S.Generator, ZT703S.Subscription, ZT703S.Logic, ZT703S.Panel)>/*ÿ*/]
            struct Start { }
        }

        /**
            The files of the instrument: settings, theme and calibrations, one pack each, on its own disk. A file is
            the pack as it goes on a wire and a CRC-32 of those bytes after it.
        */
        [SendQueue(2)]
        interface ZT703SStoredFile : Connects<ZT703S, ZT703S>
        {
            [_____lr_____<(ZT703S.SavedSettings, ZT703S.SavedQc, ZT703S.SavedTheme, ZT703S.SavedZero, ZT703S.SavedGain, ZT703S.SavedPwm, ZT703S.SavedInterleave, ZT703S.SavedMatch, ZT703S.SavedGuard, ZT703S.SavedSettingsMore, ZT703S.SavedThemeMore)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument.
        [SendQueue(8)]
        interface DSO5012HLink : Connects<DSO5012H, Viewer>
        {
            [l____________<(DSO5012H.Info, DSO5012H.Health, DSO5012H.Frame, DSO5012H.Samples, DSO5012H.Problem, DSO5012H.Horizontal, DSO5012H.Vertical, DSO5012H.Trigger, DSO5012H.Panel, DSO5012H.Calibration, DSO5012H.Subscription)>/*Ā*/]
            [____________r<(GetState, ResetSettings, DSO5012H.ReadMemory, DSO5012H.Horizontal, DSO5012H.Vertical, DSO5012H.Trigger, DSO5012H.Panel, DSO5012H.Calibration, DSO5012H.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument, between it and a console of the same computer.
        [SendQueue(16)]
        interface DSO510Link : Connects<DSO510, Viewer>
        {
            [l____________<(DSO510.Info, DSO510.Health, DSO510.Frame, DSO510.Measurements, DSO510.StreamScale, DSO510.Samples, LostSamples, Captures, CaptureData, DSO510.Done, DSO510.Problem, DSO510.Network, DSO510.Paired, DSO510.Horizontal, DSO510.Vertical, DSO510.Trigger, DSO510.Generator, DSO510.Panel, DSO510.Logic, DSO510.Subscription)>/*Ā*/]
            [____________r<(GetState, AutoSet, AutoZero, SaveCapture, SaveSettings, ResetSettings, PowerOff, DSO510.PressKey, Beep, DSO510.UpdateFirmware, DSO510.UpdatePage, ListCaptures, ReadCapture, DeleteCapture, DSO510.Pair, DSO510.Unpair, DSO510.Horizontal, DSO510.Vertical, DSO510.Trigger, DSO510.Generator, DSO510.Panel, DSO510.Logic, DSO510.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /**
            The settings file of the instrument, DSO510.ADH on its drive: Horizontal, Vertical, Trigger, Generator,
            Panel, Logic and Memory packs, framed ( the framing of a serial link: a CRC-32C per pack, so a damaged pack is
            dropped and its settings keep their defaults ). Only the instrument writes and reads it.
        */
        [SendQueue(2)]
        interface DSO510SettingsFile : Connects<DSO510, DSO510>
        {
            [_____lr_____<(DSO510.Horizontal, DSO510.Vertical, DSO510.Trigger, DSO510.Generator, DSO510.Panel, DSO510.Logic, DSO510.Memory)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument.
        [SendQueue(8)]
        interface DSOTC3Link : Connects<DSOTC3, Viewer>
        {
            [l____________<(DSOTC3.Info, DSOTC3.Status, DSOTC3.Frame, DSOTC3.Roll, DSOTC3.Lost, DSOTC3.Tester, DSOTC3.Problem, DSOTC3.Vertical, DSOTC3.Horizontal, DSOTC3.Trigger, DSOTC3.Generator, DSOTC3.Subscription)>/*Ā*/]
            [____________r<(GetState, DSOTC3.Press, DSOTC3.WriteTester, DSOTC3.Vertical, DSOTC3.Horizontal, DSOTC3.Trigger, DSOTC3.Generator, DSOTC3.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The wire of the instrument ( UART, framed, or USB CDC ), between it and a console of the same computer.
        [SendQueue(8)]
        interface DSO150Link : Connects<DSO150, Viewer>
        {
            [l____________<(DSO150.Info, DSO150.Frame, DSO150.StreamScale, DSO150.Samples, LostSamples, Done, DSO150.Problem, DSO150.Horizontal, DSO150.Vertical, DSO150.Trigger, DSO150.Generator, DSO150.Subscription, DSO150.Calibration)>/*Ā*/]
            [____________r<(GetState, ForceTrigger, Restart, DSO150.LineSpeed, DSO150.PressKey, DSO150.Horizontal, DSO150.Vertical, DSO150.Trigger, DSO150.Generator, DSO150.Subscription, DSO150.Calibration)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument, between it and a console of the same computer.
        [SendQueue(16)]
        interface FNIRSI1013DLink : Connects<FNIRSI1013D, Viewer>
        {
            [l____________<(FNIRSI1013D.Info, FNIRSI1013D.Health, FNIRSI1013D.Frame, FNIRSI1013D.Segments, FNIRSI1013D.Counter, FNIRSI1013D.StreamInfo, FNIRSI1013D.StreamData, FNIRSI1013D.StreamEnd, FNIRSI1013D.Files, FNIRSI1013D.FileData, FNIRSI1013D.Screen, FNIRSI1013D.Report, FNIRSI1013D.Done, FNIRSI1013D.Problem, FNIRSI1013D.Channel, FNIRSI1013D.Horizontal, FNIRSI1013D.Trigger, FNIRSI1013D.Sequence, FNIRSI1013D.Generator, FNIRSI1013D.CounterSetup, FNIRSI1013D.Panel, FNIRSI1013D.Subscription)>/*Ā*/]
            [____________r<(GetState, AutoSet, FNIRSI1013D.Arm, Force, Stop, FNIRSI1013D.ReadSegment, FNIRSI1013D.StreamStart, FNIRSI1013D.SavePicture, FNIRSI1013D.SaveWaveform, FNIRSI1013D.ListFiles, FNIRSI1013D.ReadFile, FNIRSI1013D.DeleteFile, ReadScreen, FNIRSI1013D.SetClock, SaveSettings, ResetSettings, FNIRSI1013D.GetReport, FNIRSI1013D.UpdateFirmware, Restart, FNIRSI1013D.EnterFel, FNIRSI1013D.Channel, FNIRSI1013D.Horizontal, FNIRSI1013D.Trigger, FNIRSI1013D.Sequence, FNIRSI1013D.Generator, FNIRSI1013D.CounterSetup, FNIRSI1013D.Panel, FNIRSI1013D.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument, between it and a console of the same computer.
        [SendQueue(8)]
        interface FNIRSI2C23TLink : Connects<FNIRSI2C23T, Viewer>
        {
            [l____________<(FNIRSI2C23T.Info, FNIRSI2C23T.Health, FNIRSI2C23T.Frame, FNIRSI2C23T.Roll, FNIRSI2C23T.MeterReading, FNIRSI2C23T.UpdateStatus, FNIRSI2C23T.ScreenshotSaved, FNIRSI2C23T.ZeroDone, FNIRSI2C23T.Problem, Captures, CaptureData, FNIRSI2C23T.Done, FNIRSI2C23T.Horizontal, FNIRSI2C23T.Vertical, FNIRSI2C23T.Trigger, FNIRSI2C23T.Generator, FNIRSI2C23T.Meter, FNIRSI2C23T.Panel, MeterSubscription)>/*Ā*/]
            [____________r<(GetState, FNIRSI2C23T.PressKey, AutoSet, FNIRSI2C23T.Screenshot, Beep, PowerOff, SaveSettings, AutoZero, SaveCapture, ListCaptures, ReadCapture, DeleteCapture, FNIRSI2C23T.UpdateFirmware, FNIRSI2C23T.Horizontal, FNIRSI2C23T.Vertical, FNIRSI2C23T.Trigger, FNIRSI2C23T.Generator, FNIRSI2C23T.Meter, FNIRSI2C23T.Panel, MeterSubscription)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument, between it and a console of the same computer.
        [SendQueue(16)]
        interface FNIRSI2C53TLink : Connects<FNIRSI2C53T, Viewer>
        {
            [l____________<(FNIRSI2C53T.Info, FNIRSI2C53T.Health, FNIRSI2C53T.Frame, FNIRSI2C53T.MeterReading, FNIRSI2C53T.FirmwareSlots, FNIRSI2C53T.Done, FNIRSI2C53T.Problem, FNIRSI2C53T.Horizontal, FNIRSI2C53T.Vertical, FNIRSI2C53T.Trigger, FNIRSI2C53T.Generator, FNIRSI2C53T.GeneratorWave, FNIRSI2C53T.Meter, FNIRSI2C53T.Panel, FNIRSI2C53T.Backlight, MeterSubscription)>/*Ā*/]
            [____________r<(GetState, FNIRSI2C53T.MeterAutoSelect, FNIRSI2C53T.PressKey, Beep, AutoZero, SaveSettings, ResetSettings, PowerOff, FNIRSI2C53T.UpdateFirmware, FNIRSI2C53T.InstallFirmware, FNIRSI2C53T.Horizontal, FNIRSI2C53T.Vertical, FNIRSI2C53T.Trigger, FNIRSI2C53T.Generator, FNIRSI2C53T.GeneratorWave, FNIRSI2C53T.Meter, FNIRSI2C53T.Panel, FNIRSI2C53T.Backlight, MeterSubscription)>/*ÿ*/]
            struct Start { }
        }

        /// The USB serial port of the instrument, between it and a console of the same computer.
        [SendQueue(8)]
        interface Hantek2xx2Link : Connects<Hantek2xx2, Viewer>
        {
            [l____________<(Hantek2xx2.Info, Hantek2xx2.Health, Hantek2xx2.State, Hantek2xx2.Frame, Hantek2xx2.ZeroInterleave, Hantek2xx2.MeterReading, Hantek2xx2.ScreenRow, Hantek2xx2.Diagnostics, Hantek2xx2.Done, Hantek2xx2.Problem, Hantek2xx2.Vertical, Hantek2xx2.Horizontal, Hantek2xx2.Trigger, Hantek2xx2.Spectrum, Hantek2xx2.Generator, Hantek2xx2.Meter, Hantek2xx2.Panel, Hantek2xx2.Subscription, Hantek2xx2.WaveTable)>/*Ā*/]
            [____________r<(GetState, AutoSet, ForceTrigger, Hantek2xx2.ZeroCalibrate, Hantek2xx2.ZeroClear, Hantek2xx2.ReadZeroInterleave, ResetSettings, Hantek2xx2.PressKey, ResetStatistics, ReadScreen, Hantek2xx2.GetDiagnostics, Hantek2xx2.Vertical, Hantek2xx2.Horizontal, Hantek2xx2.Trigger, Hantek2xx2.Spectrum, Hantek2xx2.Generator, Hantek2xx2.Meter, Hantek2xx2.Panel, Hantek2xx2.Subscription, Hantek2xx2.WaveTable)>/*ÿ*/]
            struct Start { }
        }

        // What the viewers send to each instrument, for a program between them - the gateway - which reads it on the way:
        // the packs of the instrument's link, received by Viewer as the instrument receives them. Nothing is sent over
        // these links; their packs and bytes are those of the link of the instrument.

        /// The viewers of STM32G431 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct STM32G431Peers : Host { }

        interface STM32G431Requests : Connects<Viewer, STM32G431Peers>
        {
            [____________r<(GetState, ForceTrigger, Restart, STM32G474.Bootloader, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.WaveTable, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of VDS3102 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct VDS3102Peers : Host { }

        interface VDS3102Requests : Connects<Viewer, VDS3102Peers>
        {
            [____________r<(GetState, AutoSet, ForceTrigger, SaveSettings, Restart, VDS3102.LevelToMiddle, VDS3102.Vertical, VDS3102.Horizontal, VDS3102.Trigger, VDS3102.EdgeTrigger, VDS3102.PulseTrigger, VDS3102.SlopeTrigger, VDS3102.VideoTrigger, VDS3102.RuntTrigger, VDS3102.WindowTrigger, VDS3102.DropoutTrigger, VDS3102.HighResolution, VDS3102.Spectrum, VDS3102.Outputs, VDS3102.Network, VDS3102.Acquisition, VDS3102.Subscription, VDS3102.ReadMemory, VDS3102.SelfCalibrate, VDS3102.RestoreFactoryCalibration, VDS3102.OffsetDac, VDS3102.TriggerShift, VDS3102.FullScale, VDS3102.FineGain, VDS3102.CoarseGain, VDS3102.TriggerValue, VDS3102.NextAdcPhase, VDS3102.BoardIdentity, VDS3102.StoreCalibration, VDS3102.ReadCalibration, VDS3102.ReadCalibrationScript, VDS3102.BenchCalibration, VDS3102.CalibrationScript, VDS3102.ReadFlash, VDS3102.UpdateBegin, VDS3102.UpdateData, VDS3102.UpdateWrite, VDS3102.PairKeys, VDS3102.PairCommit, VDS3102.ClearKeys, VDS3102.ZoomSpans, VDS3102.History, VDS3102.ReadHistory, VDS3102.Mask, VDS3102.MaskTest, VDS3102.Generator, VDS3102.GatewayAt)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of STM32F103 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct STM32F103Peers : Host { }

        interface STM32F103Requests : Connects<Viewer, STM32F103Peers>
        {
            [____________r<(GetState, ForceTrigger, Restart, STM32F103.Horizontal, STM32F103.Vertical, STM32F103.Trigger, STM32F103.Generator, STM32F103.Subscription, STM32F103.Calibration)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of STM32G474 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct STM32G474Peers : Host { }

        interface STM32G474Requests : Connects<Viewer, STM32G474Peers>
        {
            [____________r<(GetState, ForceTrigger, Restart, STM32G474.Bootloader, STM32G474.Horizontal, STM32G474.Vertical, STM32G474.Trigger, STM32G474.Square, STM32G474.Wave, STM32G474.WaveTable, STM32G474.Subscription, STM32G474.Calibration, STM32G474.Wiring)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of ZT703S as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct ZT703SPeers : Host { }

        interface ZT703SRequests : Connects<Viewer, ZT703SPeers>
        {
            [____________r<(GetState, ZT703S.Run, Stop, ZT703S.Single, Force, ZT703S.AutoSetup, ResetStatistics, ZT703S.PressKey, ReadScreen, ZT703S.ArbitraryTable, ZT703S.ZeroScope, ZT703S.CancelZero, SaveCapture, ZT703S.ListCaptures, ZT703S.ReadCapture, ZT703S.DeleteCapture, ZT703S.Channel, ZT703S.Horizontal, ZT703S.Trigger, ZT703S.Mode, ZT703S.MeterSettings, ZT703S.Generator, ZT703S.Subscription, ZT703S.Logic, ZT703S.Panel)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of DSO5012H as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct DSO5012HPeers : Host { }

        interface DSO5012HRequests : Connects<Viewer, DSO5012HPeers>
        {
            [____________r<(GetState, ResetSettings, DSO5012H.ReadMemory, DSO5012H.Horizontal, DSO5012H.Vertical, DSO5012H.Trigger, DSO5012H.Panel, DSO5012H.Calibration, DSO5012H.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of DSO510 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct DSO510Peers : Host { }

        interface DSO510Requests : Connects<Viewer, DSO510Peers>
        {
            [____________r<(GetState, AutoSet, AutoZero, SaveCapture, SaveSettings, ResetSettings, PowerOff, DSO510.PressKey, Beep, DSO510.UpdateFirmware, DSO510.UpdatePage, ListCaptures, ReadCapture, DeleteCapture, DSO510.Pair, DSO510.Unpair, DSO510.Horizontal, DSO510.Vertical, DSO510.Trigger, DSO510.Generator, DSO510.Panel, DSO510.Logic, DSO510.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of DSOTC3 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct DSOTC3Peers : Host { }

        interface DSOTC3Requests : Connects<Viewer, DSOTC3Peers>
        {
            [____________r<(GetState, DSOTC3.Press, DSOTC3.WriteTester, DSOTC3.Vertical, DSOTC3.Horizontal, DSOTC3.Trigger, DSOTC3.Generator, DSOTC3.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of DSO150 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct DSO150Peers : Host { }

        interface DSO150Requests : Connects<Viewer, DSO150Peers>
        {
            [____________r<(GetState, ForceTrigger, Restart, DSO150.LineSpeed, DSO150.PressKey, DSO150.Horizontal, DSO150.Vertical, DSO150.Trigger, DSO150.Generator, DSO150.Subscription, DSO150.Calibration)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of FNIRSI1013D as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct FNIRSI1013DPeers : Host { }

        interface FNIRSI1013DRequests : Connects<Viewer, FNIRSI1013DPeers>
        {
            [____________r<(GetState, AutoSet, FNIRSI1013D.Arm, Force, Stop, FNIRSI1013D.ReadSegment, FNIRSI1013D.StreamStart, FNIRSI1013D.SavePicture, FNIRSI1013D.SaveWaveform, FNIRSI1013D.ListFiles, FNIRSI1013D.ReadFile, FNIRSI1013D.DeleteFile, ReadScreen, FNIRSI1013D.SetClock, SaveSettings, ResetSettings, FNIRSI1013D.GetReport, FNIRSI1013D.UpdateFirmware, Restart, FNIRSI1013D.EnterFel, FNIRSI1013D.Channel, FNIRSI1013D.Horizontal, FNIRSI1013D.Trigger, FNIRSI1013D.Sequence, FNIRSI1013D.Generator, FNIRSI1013D.CounterSetup, FNIRSI1013D.Panel, FNIRSI1013D.Subscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of FNIRSI2C23T as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct FNIRSI2C23TPeers : Host { }

        interface FNIRSI2C23TRequests : Connects<Viewer, FNIRSI2C23TPeers>
        {
            [____________r<(GetState, FNIRSI2C23T.PressKey, AutoSet, FNIRSI2C23T.Screenshot, Beep, PowerOff, SaveSettings, AutoZero, SaveCapture, ListCaptures, ReadCapture, DeleteCapture, FNIRSI2C23T.UpdateFirmware, FNIRSI2C23T.Horizontal, FNIRSI2C23T.Vertical, FNIRSI2C23T.Trigger, FNIRSI2C23T.Generator, FNIRSI2C23T.Meter, FNIRSI2C23T.Panel, MeterSubscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of FNIRSI2C53T as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct FNIRSI2C53TPeers : Host { }

        interface FNIRSI2C53TRequests : Connects<Viewer, FNIRSI2C53TPeers>
        {
            [____________r<(GetState, FNIRSI2C53T.MeterAutoSelect, FNIRSI2C53T.PressKey, Beep, AutoZero, SaveSettings, ResetSettings, PowerOff, FNIRSI2C53T.UpdateFirmware, FNIRSI2C53T.InstallFirmware, FNIRSI2C53T.Horizontal, FNIRSI2C53T.Vertical, FNIRSI2C53T.Trigger, FNIRSI2C53T.Generator, FNIRSI2C53T.GeneratorWave, FNIRSI2C53T.Meter, FNIRSI2C53T.Panel, FNIRSI2C53T.Backlight, MeterSubscription)>/*ÿ*/]
            struct Start { }
        }

        /// The viewers of Hantek2xx2 as that instrument hears them; no program, as Store. <see cref='InTS'/>
        struct Hantek2xx2Peers : Host { }

        interface Hantek2xx2Requests : Connects<Viewer, Hantek2xx2Peers>
        {
            [____________r<(GetState, AutoSet, ForceTrigger, Hantek2xx2.ZeroCalibrate, Hantek2xx2.ZeroClear, Hantek2xx2.ReadZeroInterleave, ResetSettings, Hantek2xx2.PressKey, ResetStatistics, ReadScreen, Hantek2xx2.GetDiagnostics, Hantek2xx2.Vertical, Hantek2xx2.Horizontal, Hantek2xx2.Trigger, Hantek2xx2.Spectrum, Hantek2xx2.Generator, Hantek2xx2.Meter, Hantek2xx2.Panel, Hantek2xx2.Subscription, Hantek2xx2.WaveTable)>/*ÿ*/]
            struct Start { }
        }
    }
}
