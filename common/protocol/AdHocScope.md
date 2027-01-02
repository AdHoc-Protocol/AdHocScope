# Deployment description of AdHocScope

The generator puts the code into the folder `AdHocScope` next to this file. A line that ends with a second link is a
route: that part is copied there. Run `AdHocAgent AdHocScope.cs` in this folder.

## Hosts
An instrument has no route: its firmware builds from the received folder ( the STM32G431 does ), or gets a
route when it is ported.

- 📁[InC](AdHocScope/InC)
  - 📁[DSO150](AdHocScope/InC/DSO150)
  - 📁[DSO5012H](AdHocScope/InC/DSO5012H)
  - 📁[DSO510](AdHocScope/InC/DSO510)
  - 📁[DSOTC3](AdHocScope/InC/DSOTC3)
  - 📁[FNIRSI1013D](AdHocScope/InC/FNIRSI1013D)
  - 📁[FNIRSI2C23T](AdHocScope/InC/FNIRSI2C23T)
  - 📁[FNIRSI2C53T](AdHocScope/InC/FNIRSI2C53T)
  - 📁[STM32F103](AdHocScope/InC/STM32F103)
  - 📁[STM32G431](AdHocScope/InC/STM32G431)
  - 📁[STM32G474](AdHocScope/InC/STM32G474)
  - 📁[VDS3102](AdHocScope/InC/VDS3102)
  - 📁[ZT703S](AdHocScope/InC/ZT703S)
- 📁[InCS](AdHocScope/InCS)
  - 📁[Viewer](AdHocScope/InCS/Viewer)
  - 📁[ZT703S](AdHocScope/InCS/ZT703S)
- 📁[InRS](AdHocScope/InRS)
  - 📁[Hantek2xx2](AdHocScope/InRS/Hantek2xx2)
- 📁[InTS](AdHocScope/InTS)
  - 📁[Store](AdHocScope/InTS/Store)
  - 📁[Viewer](AdHocScope/InTS/Viewer) the viewer and its data files [](../typescript/protocol/Viewer/)
