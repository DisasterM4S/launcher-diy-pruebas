; Omega Ruby USA Rev. 2, ARM mode, little endian.
; Assemble each block independently with Keystone at its annotated address,
; omitting lines that start with ";". The Java adapter embeds the resulting bytes.
; DllBox uses a reference base of 0x6FA000. All of its branches are relative.
; Box 8 (index 7) is Muertos. The transfer commits only when all deaths fit.

; TRANSFER @ 0x579a00
; r0 = active party, r1 = saved box layout, r2 = first record of Muertos.
; Return number moved, -1 if every member fainted, -2 if storage is full.
push {r4-r11, r12, lr}
mov r4, r0
mov r5, r1
mov r6, r2
ldrb r7, [r4, #0x18]
cmp r7, #6
bhi no_deaths
mov r8, #0
mov r9, #0
mov r10, #0
check_member:
cmp r8, r7
bhs checked_party
ldr r0, [r4, r8, lsl #2]
ldr r0, [r0, #0xc]
bl #0x153174
cmp r0, #0
moveq r0, #1
orreq r9, r9, r0, lsl r8
addeq r10, r10, #1
add r8, r8, #1
b check_member
checked_party:
cmp r10, #0
beq no_deaths
cmp r10, r7
beq wipe
mov r11, #0
mov r8, #0
mov r0, r6
check_capacity:
ldr r1, [r0]
ldrh r2, [r0, #8]
orrs r1, r1, r2
addeq r11, r11, #1
cmp r11, r10
bhs commit
add r0, r0, #232
add r8, r8, #1
cmp r8, #30
blo check_capacity
mvn r0, #1
pop {r4-r11, r12, pc}
commit:
add r0, r5, #0xee
adr r1, box_name
mov r2, #34
bl #0x300b28
ldrb r0, [r5, #0x43e]
cmp r0, #8
movlo r0, #8
strblo r0, [r5, #0x43e]
mov r8, #0
copy_deaths:
mov r0, #1
tst r9, r0, lsl r8
beq next_member
next_slot:
ldr r1, [r6]
ldrh r2, [r6, #8]
orrs r1, r1, r2
addne r6, r6, #232
bne next_slot
ldr r0, [r4, r8, lsl #2]
mov r1, r6
bl #0x4d299c
add r6, r6, #232
next_member:
add r8, r8, #1
cmp r8, r7
blo copy_deaths
remove_deaths:
subs r7, r7, #1
bmi done
mov r0, #1
tst r9, r0, lsl r7
beq remove_deaths
mov r0, r4
mov r1, r7
bl #0x3b5e0c
b remove_deaths
done:
mov r0, r10
pop {r4-r11, r12, pc}
wipe:
mvn r0, #0
pop {r4-r11, r12, pc}
no_deaths:
mov r0, #0
pop {r4-r11, r12, pc}
box_name:
.byte 0x4d,0,0x75,0,0x65,0,0x72,0,0x74,0,0x6f,0,0x73,0
.space 20

; BATTLE_RETURN @ 0x579c00
push {r0-r3, r12, lr}
mrs r3, cpsr
push {r3, r12}
ldr r3, manager
ldr r3, [r3]
cmp r3, #0
beq resume
ldr r3, [r3, #0x1c]
cmp r3, #0
beq resume
ldr r0, [r3, #0x14]
cmp r0, #0
beq resume
ldr r3, [r3]
cmp r3, #0
beq resume
ldr r1, layout_offset
ldr r2, morts_offset
add r1, r3, r1
add r2, r3, r2
bl #0x579a00
cmn r0, #2
blo resume
ldr r1, reset_flag
mov r2, #1
strb r2, [r1]
resume:
pop {r3, r12}
msr cpsr_f, r3
pop {r0-r3, r12, lr}
str r0, [r4, #0x48]
b #0x3e8d80
manager:
.word 0x0062f7c4
layout_offset:
.word 0x3554
morts_offset:
.word 0x3b5ec

reset_flag:
.word 0x006310e1

; DEPOSIT @ 0x579d00
cmp r2, #7
moveq r0, #0
bxeq lr
push {r3-r8, r9, lr}
b #0x459d30

; withdraw-cancel @ 0x7197f0
cmp r1, #7
beq #0x70f904
mov r3, #1
b #0x70f854

; organize-red @ 0x719800
cmp r0, #0
    beq dispatch
    cmp r0, #3
    beq dispatch
    cmp r0, #8
    beq dispatch
    cmp r0, #18
    bhs dispatch
    ldrh ip, [r4, #0x20]
    cmp ip, #7
    bne dispatch
    ldrb ip, [r4, #0x1e]
    cmp ip, #30
    blo cancel
dispatch:
    cmp r0, #0x13
    b #0x705014
cancel:
    b #0x7056d4

; organize-blue @ 0x719844
cmp r7, #30
    bhs dispatch
    ldrh r0, [r5, #0x20]
    cmp r0, #7
    beq #0x6ffaf0
dispatch:
    ldrb r0, [r5, #0x1d]
    b #0x6ff9e4

; organize-green @ 0x719860
ldrsh r2, [r5, #0x20]
    cmp r2, #7
    beq #0x6ffaf0
    b #0x6ff8cc

; organize-touch @ 0x719870
cmp r7, #30
    bhs dispatch
    ldrh r0, [r5, #0x20]
    cmp r0, #7
    beq #0x6ffaf0
dispatch:
    strb r7, [r5, #0x1e]
    b #0x6ffb54

; organize-destination @ 0x71988c
cmp r4, #30
    bhs dispatch
    ldr ip, [sp, #0x48]
    ldrsh ip, [ip, #0x20]
    cmp ip, #7
    beq #0x7097dc
dispatch:
    cmp r4, #0xff
    b #0x70973c

