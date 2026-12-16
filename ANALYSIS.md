# ผลตรวจไฟล์ MiSide ที่ใช้พัฒนา

ตรวจโดยตรงจากโฟลเดอร์เกมบน Windows x64 เมื่อ 15 ธันวาคม 2026

- Data/Version.txt ระบุ VERSION 0.93L
- BepInEx 6.0.0-be.697, Unity 2021.3.35f1, CoreCLR 6.0.7 ตาม LogOutput.log
- GameAssembly.dll ขนาด 22,411,776 ไบต์ SHA-256 `96346A02014F4E1EFAD20E7D433B474A8E558FCFFCEC18B7F15C219FFACF46E5`
- global-metadata.dat ขนาด 5,173,460 ไบต์ เริ่มด้วย `AF 1B B1 FA 1D 00 00 00` รุ่น 29 SHA-256 `D034EB17B4285153B9BD9BED2A43C963B7740D4E502A29CAEC09661965DEB9CB`
- ตรวจชื่อและ signature ด้วย Mono.Cecil จาก BepInEx/interop/Assembly-CSharp.dll และตรวจซ้ำกับ runtime ในโปรไฟล์ทดสอบ ข้อมูล interop ไม่ได้เปิดเผยโค้ด C# ต้นฉบับภายใน GameAssembly

## ระบบที่พบ

| สิ่งที่พบ | วิธีใช้และข้อจำกัด |
|---|---|
| Scene_Load.SaveGame(), Scene_Load.SilentSave(int) | ติด Harmony prefix ระงับงานเขียนสองทางนี้ระหว่างคืนค่า การเรียกเองอาจเขียน Continue จึงไม่ใช้เป็น serializer ของมอด |
| Menu.ButtonContinue(), World.scrgc, GameController.scrpm, cameraPlayer | เริ่มจากเมนูได้เมื่อบรรทัดแรกของ Save/Continue ตรงกับฉากเป้าหมาย รอให้พร้อมก่อนคืนค่า |
| GameController.inventoryKeysCase, AddKeyItem(GameObject), RemoveKeyItem(GameObject), PlayerMove.item | inventoryKeysCase เป็นรายการ GameObject และเป็น null ได้เมื่อว่าง เก็บเส้นทางและเทียบก่อนโหลด การเพิ่มหรือลบอาจเรียกอีเวนต์ จึงหยุดเมื่อรายการเปลี่ยน |
| PlayerMove.rotX, rotY, rb และกล้อง | ผู้เล่นอยู่ใน DontDestroyOnLoad ต้องคืนค่า parent ของกล้องด้วย การคืนเฉพาะ world rotation ทำให้มุมผิดหลัง LateUpdate ในการทดลองครั้งแรก |
| Trigger_Event, Events_IntMemory, ObjectInteractive, ObjectDoor, Player_NeedItem | เก็บเฉพาะสมาชิกที่ระบุไว้ใน GameState.cs ป้องกัน TargetEnter/TargetExit ชั่วคราวตอนนำค่ากลับ |
| MitaPerson.animMita, nma, Animator, PlayableDirector | เก็บแอนิเมชันบางเลเยอร์ ข้าม transition งดการย้อน AI ที่กำลังเดินและ Timeline ที่เล่นอยู่ |
| Dialogue_3DText, GameController.cutsceneRun, PlayerMove.animationRun | ใช้ปฏิเสธสถานะที่ไม่สามารถคืน coroutine, เสียงและคิว event ได้ครบ |
| ConsoleUnlocker 1.2.1 | ตรวจ IL ของ Update และฟิลด์ keybinds พบว่า TogglePause เรียก Time.timeScale โดยตรง มอดปรับ dictionary ในหน่วยความจำเมื่อชนเท่านั้น ในโปรไฟล์ทดสอบ Console Unlocker มองหา plugins/ConsoleUnlocker/keybinds.json และใช้ค่าเริ่มต้นเมื่อไม่มีไฟล์นั้น |

## ขอบเขตการทดลอง

ใช้เกมสำเนาเปลี่ยนชื่อบริษัทเฉพาะในสำเนาเป็น QSLAB15 เพื่อแยก persistentDataPath และคัดลอกเซฟไว้ทดลอง เปิดด้วย -batchmode และ Console Unlocker โดยไม่เปิดมอดโมเดล ดำเนินการผ่าน Tests/Lab.cs ในบิลด์ทดสอบ สั่ง Controller.Request ซึ่งเป็นจุดเดียวกับที่ปุ่มลัดเรียก ไม่มีตัวขับทดสอบใน DLL สำหรับใช้งาน

การโหลดฉาก gameplay จากเมนูด้วย SceneManager โดยตรงทำให้ World.Start ขาด GameController ส่วนการเข้าผ่าน Menu.ButtonContinue สร้าง GameController พร้อม PlayerMove ใน DontDestroyOnLoad จึงใช้ทางหลังเมื่ออยู่ที่เมนู การข้ามฉากจากเกมที่สร้างตัวควบคุมแล้วมีเงื่อนไขต่างออกไป

หลักฐานเก็บไว้ใน Tests/Evidence ไฟล์ Camera-Diagnosis และ Restart-Recovery แสดงการทดลองก่อนแก้กล้องและการย้อนกลับที่เกิดขึ้นจริง ไฟล์ save, restart และ cross แสดงผลหลังแก้

ใน cross-crlf-seed.txt ไฟล์ Continue ที่จัดเตรียมในโปรไฟล์ทดสอบใช้ CRLF ทุกบรรทัด เกมเขียนกลับเป็น LF ระหว่างค่าและจบด้วย CRLF จึงนับไฟล์นี้เป็นรายการลบและเพิ่มในการเทียบทั้งรอบ ใช้รูปแบบที่เกมเขียนเองในรอบถัดไป และตรวจ SHA-256 อีกครั้งทันทีทั้งก่อนและหลังคำสั่งโหลดใน cross.txt ได้ค่าเท่ากันครบ 9 ไฟล์ รอบเปิดเกมใหม่จากไฟล์สำรองก็เท่ากันทั้งชุด
