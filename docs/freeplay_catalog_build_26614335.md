# FreePlay 本地曲谱资源盘点

- 来源：`26614335`
- 方法：从本地 Unity Addressables `catalog.bin` 中提取 `FreePlay_track.<key>_<difficulty>` 键。
- 说明：catalog 键只能证明目录中登记了资源，不能单独证明曲目可正常游玩；测试键和旧资源需另行验证。

- 曲目资源键：33 个
- 有内嵌曲目元数据：30 个
- 只有资源键、没有内嵌元数据：3 个
- 只有内嵌元数据、没有曲谱资源键：0 个

| Key | 难度资源后缀 | 元数据标题（若有） |
|---|---|---|
| `anaudiencewithhades` | 0, 1 | An Audience with Hades |
| `asongofbluelightwithinthebrambles` | 0, 1 | A Song of Blue Light within the Brambles |
| `astoryofamoment` | 0, 1 | A Story of a Moment feat. Sennzai, Seungbin Park,  |
| `bouncingstars` | 0, 1 | Bouncing Stars |
| `catscatsseesaw` | 0, 1 | Cats, Cats, See-saw? feat. MYULee |
| `christmasoftheoldones` | 0, 1 | Christmas of the Old Ones |
| `devourer` | 0, 1 | Devourer |
| `fantasiasonatazero` | 0, 1 | Fantasia Sonata Zero |
| `flameoftheheretic` | 0, 1 | Flame of the Heretic |
| `funkotsusaishincasino` | 0, 1 | 粉骨砕身カジノゥ |
| `furfur` | 0, 1 | Furfur |
| `heartcore` | 0, 1 | Heartcore feat. 모구구 |
| `hinadori` | 0, 1 | 不死鳳雛 |
| `idontbelieveineternity` | 0, 1 | I Don't Believe in Eternity |
| `illsayitforyou` | 0, 1 | I'll say it for you! feat. Nanahira |
| `lafictionmecanique` | 0, 1 | La fiction mécanique feat. 妃那子 |
| `littlewitchsworkshop` | 0, 1 | Little Witch’s Workshop |
| `luckycoaster` | 0, 1 | Lucky Coaster |
| `nientumfortunewaltz` | 0, 1 | Nientum Fortune Waltz |
| `odearlittlewitch` | 0, 1 | Oh, dear little witch |
| `pupa` | 0, 1 | PUPA |
| `pupasakuzyolatinremix` | 0, 1 | PUPA (Sakuzyo Latin Remix) |
| `reendofadream` | 0, 1, 2 | Re：End of a Dream |
| `runintheshining` | 0, 1 | Run in the Shining! |
| `secretbasilica` | 0, 1 | Secret Basilica |
| `singingofeternity` | 0, 1 | Singing of Eternity |
| `test` | 0, 1 | — |
| `testfreeplaymusic` | 0 | — |
| `theaterdoll` | 0, 1 | — |
| `theaterdollflipcrack` | 0, 1 | Theater Doll ~Flip-Crack~ |
| `viceversa` | 0, 1 | Vice Versa |
| `waltzofthecinder` | 0, 1 | Waltz of the Cinder feat. Sennzai |
| `xenoscars` | 0, 1 | Xenoscars |

资源键中没有元数据的条目应视为待核验项，不自动加入离线歌单。
