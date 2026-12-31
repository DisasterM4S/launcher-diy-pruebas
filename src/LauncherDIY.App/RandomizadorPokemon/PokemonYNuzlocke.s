; Battle result observer for Pokémon Y (USA) at 0x13CA20, in the unreached function that also holds the
; permadeath and healing routines. Same code as OmegaRubyNuzlocke.s: the battle result hook is 0x3C7430
; (directly, or after the healing reset), and the mailbox lives past the original BSS end (0x660918).
; r4 is the field battle state and r11 is the live save wrapper.
; Each of eight 240-byte records starts with its publication sequence.
push {r1-r3, r12, lr}
ldr r0, [r4, #0x18]
ldrb r1, [r0]
cmp r1, #0
bne resume
ldrb r2, [r0, #0x11c]
cmp r2, #0
beq resume
cmp r2, #5
bhi resume
ldr r1, [r0, #0x50]
cmp r1, #0
beq resume
ldrb r3, [r1, #0x18]
cmp r3, #0
beq resume
mov r12, #0
cmp r2, #5
ldrbeq r12, [r0, #0x11d]
cmp r12, r3
bhs resume
ldr r1, [r1, r12, lsl #2]
cmp r1, #0
beq resume
ldr r1, [r1, #4]
cmp r1, #0
beq resume
ldr r12, mailbox
ldr lr, [r12]
add lr, lr, #1
sub r0, lr, #1
and r0, r0, #7
rsb r0, r0, r0, lsl #4
add r0, r12, r0, lsl #4
add r0, r0, #16
strb r2, [r0, #6]
ldrh r2, [r11, #0x42]
strh r2, [r0, #4]
mov r3, #58
add r2, r0, #8
copy:
ldr ip, [r1], #4
str ip, [r2], #4
subs r3, r3, #1
bne copy
str lr, [r0]
ldr r12, mailbox
str lr, [r12]
resume:
ldr r0, [r4, #0x18]
pop {r1-r3, r12, lr}
b #0x3c7434
mailbox:
.word 0x00660940
