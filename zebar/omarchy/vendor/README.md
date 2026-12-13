# Bundled libraries

The bar loads these from here instead of from esm.sh at runtime (no third-party request, nothing that can change
under it). They are the esm.sh builds of the pinned versions; the only change is that the absolute import paths
(`"/@tauri-apps/api@2.0.2/..."`) were made relative (`"../../@tauri-apps/api@2.0.2/..."`) so they resolve inside
this folder.

| Library | Version | Licence | Source (corresponding source code) |
|---|---|---|---|
| Zebar client API (`zebar`) | 3.3.1 | GPL-3.0-only, see `../../../LICENSE` | https://github.com/glzr-io/zebar/tree/v3.3.1/packages/client-api |
| Luxon (`luxon`) | 3.4.4 | MIT, see `licenses/luxon-LICENSE.md` | https://github.com/moment/luxon/tree/3.4.4 |
| Tauri API (`@tauri-apps/api`) | 2.0.2 | Apache-2.0 OR MIT, see `licenses/tauri-apps-api-*` | https://github.com/tauri-apps/tauri/tree/%40tauri-apps/api-v2.0.2/packages/api |

The packages as published on npm: `npm pack zebar@3.3.1 luxon@3.4.4 @tauri-apps/api@2.0.2`. To fetch the same
builds again: `https://esm.sh/<path of the file below>` (then make the imports relative as above).

SHA-256 of the files as bundled here:

```
397f5ff7712ff73f86fb9ad8d27fe13ecb0812e6cd9aee49f277074eb0151460  @tauri-apps/api@2.0.2/es2022/core.mjs
2f18b6ef4ccc28633cda8ec7654e8652277fb28d07f3176bfe8655eb2404a971  @tauri-apps/api@2.0.2/es2022/dpi.mjs
1d1a67df5d7ca6fd56ce5a7ddd46918e82c890fd46f4918b5f6099e815a0cd01  @tauri-apps/api@2.0.2/es2022/event.mjs
29778871829c8157ddd6ff8f4eaef6017e585ab3e0c2733516b37d85cb159bc0  @tauri-apps/api@2.0.2/es2022/external/tslib/tslib.es6.mjs
684c7e5f3fa97752717ab1835ec92a7500c1085a60bd25764cc8daf87b95da9e  @tauri-apps/api@2.0.2/es2022/image.mjs
15c275e4768b531fa3153108743945af6f6183593f68ab0da8846ae21a44a5a1  luxon@3.4.4/es2022/luxon.bundle.mjs
63745496738050f16a670dd1be4c18ba1950a8adecc2db4b9d068d99483b8a81  luxon@3.4.4/es2022/src/datetime.mjs
3daf0326879f662edea576291f34a78d542567f7bc1380199207882e4183ee5f  luxon@3.4.4/es2022/src/duration.mjs
0de699158e87b4b76464fc46d14d7ee0fdb0cf4799c9b3abee59ac430864cbeb  luxon@3.4.4/es2022/src/info.mjs
ff96261441e63a72e1d31a3383c392a22099dfbf066a886986048dc2350cd217  luxon@3.4.4/es2022/src/interval.mjs
22468f728b947fef3c8a8b02033878ad80ee3e9f20d8e1a2cdde22dc25bc50b1  luxon@3.4.4/es2022/src/settings.mjs
e792636315e9875503825f2c64b050fb8feb8227f83a513c005f37df1572e297  luxon@3.4.4/es2022/src/zone.mjs
197adce855b184593e6b48157ea3261f002e80adbb34f190ad8f84c6dd30d709  luxon@3.4.4/es2022/src/zones/IANAZone.mjs
6cbf6affa7e3ba0c7b5cce4ffb1dc784d2c29a988ac6718b51035cac8ec16a36  luxon@3.4.4/es2022/src/zones/fixedOffsetZone.mjs
7071c76f136a1538440a469b230c22c573c48eba8bd9a8c9ca6c1549f9778bb0  luxon@3.4.4/es2022/src/zones/invalidZone.mjs
c6f272ce2012764760b1266991d28891c951638dc706d4ed32a084839bce49a5  luxon@3.4.4/es2022/src/zones/systemZone.mjs
6b216dfa2dc61e179fae80eadbbd3c6073f25a165d571f8c61b38bb4a6b2ff84  zebar@3.3.1/es2022/zebar.bundle.mjs
```
