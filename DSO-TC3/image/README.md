# Update image of a DSO-TC3

`make` builds the extension and patches it into the factory firmware V0.3 of the instrument. The factory firmware is
FNIRSI's property and is not part of this repository: download `DSO_TC3_Firmware_V0.3.zip` from the maker and put
`V0.3/DSO-TC3_V0.3.s19` into `image/stock/`.

- `DSO-TC3_V0.3.s19`: 365964 bytes, SHA-256 `9a97d5bb1a5864af6484b92f115ae827e16e3972f5ec8828362c358ba2430b61`
- the packer refuses any other file

The result is `out/DSO-TC3_adhoc.s19`. The calibration sector of the instrument is not touched; the factory file
brings the instrument back to its original state. **Not flashed to a real instrument yet.**
