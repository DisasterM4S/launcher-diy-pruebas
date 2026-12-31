
    // Assemble in Thumb mode with Keystone at 0x08F00800 to produce EmeraldPermadeath.bin.
    // Entry table used by the ROM installer. Each instruction is a Thumb branch.
    b init_battle
    b record_faint
    b end_battle
    b use_item
    b init_storage
    b storage_input
    b choose_box
    b copy_to_pc

// Emerald USA rev. 0. Only idle padding between gEnemyPartyCount and gPlayerParty
// holds the battle mask; the locked box is part of the ordinary saved PC.
init_battle:
    ldr r0, death_mask
    movs r1, #0
    strb r1, [r0]
    push {r4,r5,lr}
    ldr r0, battle_flags
    ldr r0, [r0]
    movs r1, #128
    ldr r3, init_resume
    bx r3

record_faint:
    push {r0}
    ldr r1, battle_flags
    ldr r1, [r1]
    ldr r2, excluded_battles
    tst r1, r2
    bne faint_resume
    ldr r1, battler_positions
    ldrb r1, [r1,r0]
    movs r2, #1
    tst r1, r2
    bne faint_resume
    ldr r1, battler_indexes
    lsls r0, r0, #1
    ldrh r1, [r1,r0]
    cmp r1, #6
    bhs faint_resume
    lsls r2, r2, r1
    ldr r0, death_mask
    ldrb r1, [r0]
    orrs r1, r2
    strb r1, [r0]
faint_resume:
    pop {r0}
    push {r4,r5,lr}
    lsls r0, r0, #24
    lsrs r5, r0, #24
    ldr r0, battle_flags
    ldr r3, friendship_resume
    bx r3

end_battle:
    push {lr}
    bl bury
    cmp r0, #0
    bne end_run
    pop {r3}
    mov lr, r3
    push {r4,r5,r6,lr}
    ldr r6, battle_flags
    ldr r0, [r6]
    movs r5, #2
    ldr r3, battle_resume
    bx r3
end_run:
    ldr r3, soft_reset
    bx r3

// Check the record against the actual party pointer, independent of the menu index.
use_item:
    pop {r3}
    push {r1,r2}
    ldr r1, player_party
    movs r2, #1
item_loop:
    cmp r0, r1
    beq item_test
    adds r1, #100
    lsls r2, r2, #1
    cmp r2, #64
    blo item_loop
    b item_resume
item_test:
    ldr r1, death_mask
    ldrb r1, [r1]
    tst r1, r2
    beq item_resume
    pop {r1,r2}
    movs r0, #1
    bx lr
item_resume:
    pop {r1,r2}
    push {r4,r5,r6,r7,lr}
    mov r7, r10
    mov r6, r9
    mov r5, r8
    push {r5,r6,r7}
    sub sp, #0x44
    push {r0}
    ldr r0, item_resume_address
    mov ip, r0
    pop {r0}
    bx ip

init_storage:
    push {r4,lr}
    bl original_init_storage
    movs r0, #13
    ldr r3, get_name
    bl call_r3
    ldr r1, grave_name
    movs r2, #8
write_name:
    ldrb r3, [r1]
    strb r3, [r0]
    adds r1, #1
    adds r0, #1
    subs r2, #1
    bne write_name
    pop {r4,pc}
original_init_storage:
    push {r4,r5,r6,lr}
    movs r0, #0
    ldr r3, set_current_box
    bl call_r3
    ldr r3, storage_init_resume
    bx r3

// Leave navigation and B enabled, including when dragging from a normal box.
storage_input:
    push {r4,r5,lr}
    ldr r0, storage_ptr
    ldr r0, [r0]
    ldrb r0, [r0]
    cmp r0, #13
    bne input_unrestricted
    ldr r0, cursor_area
    ldrb r0, [r0]
    cmp r0, #0
    beq input_mask_a
    cmp r0, #2
    bne input_unrestricted
input_mask_a:
    ldr r4, new_keys
    ldrh r5, [r4]
    movs r0, #1
    movs r1, r5
    bics r1, r0
    strh r1, [r4]
    bl original_storage_input
    strh r5, [r4]
    pop {r4,r5,pc}
input_unrestricted:
    bl original_storage_input
    pop {r4,r5,pc}
original_storage_input:
    push {r4,r5,lr}
    movs r3, #0
    ldr r0, cursor_handlers
    ldr r1, [r0]
    ldr r2, storage_input_resume
    bx r2

choose_box:
    push {lr}
    ldr r0, new_keys
    ldrh r1, [r0]
    ldr r2, choose_menu
    ldr r2, [r2]
    movs r0, #145
    lsls r0, r0, #2
    ldrb r2, [r2,r0]
    cmp r2, #13
    bne choose_allowed
    movs r2, #1
    bics r1, r2
choose_allowed:
    movs r0, #2
    ldr r3, choose_resume
    bx r3

copy_to_pc:
    push {r4,r5,lr}
    ldr r4, storage_ptr
    ldr r4, [r4]
    ldrb r5, [r4]
    cmp r5, #13
    bne copy_next
    movs r1, #0
    strb r1, [r4]
copy_next:
    bl original_copy_to_pc
    strb r5, [r4]
    pop {r4,r5,pc}
original_copy_to_pc:
    push {r4,r5,r6,r7,lr}
    mov r7, r8
    push {r7}
    mov r8, r0
    ldr r3, copy_to_pc_resume
    bx r3

.align 2
death_mask: .word 0x020244eb
excluded_battles: .word 0x07ff03a2
battle_flags: .word 0x02022fec
battler_positions: .word 0x02024076
battler_indexes: .word 0x0202406e
player_party: .word 0x020244ec
init_resume: .word 0x08032771
friendship_resume: .word 0x080570fd
battle_resume: .word 0x0803df79
soft_reset: .word 0x080008f5
item_resume_address: .word 0x0806bd35
get_name: .word 0x080d20d1
set_current_box: .word 0x080d1d19
storage_init_resume: .word 0x080c7779
storage_ptr: .word 0x03005d94
cursor_area: .word 0x02039d78
new_keys: .word 0x030022ee
cursor_handlers: .word 0x0857b9bc
storage_input_resume: .word 0x080cf9f5
choose_menu: .word 0x02039d04
choose_resume: .word 0x080c78f9
copy_to_pc_resume: .word 0x0806b499
grave_name: .word name_bytes
name_bytes: .byte 0xc7,0xe9,0xd9,0xe6,0xe8,0xe3,0xe7,0xff

// Check capacity before changing the party or the PC.
bury:
    push {r4,r5,r6,r7,lr}
    ldr r0, mask_again
    ldrb r4, [r0]
    cmp r4, #0
    bne has_deaths
    movs r0, #0
    pop {r4,r5,r6,r7,pc}
has_deaths:
    movs r1, #0
    strb r1, [r0]
    movs r6, #0
    movs r0, r4
count_deaths:
    lsrs r0, r0, #1
    bcc no_death_bit
    adds r6, #1
no_death_bit:
    cmp r0, #0
    bne count_deaths
    movs r5, #0
check_capacity:
    movs r0, #13
    movs r1, r5
    movs r2, #5
    ldr r3, get_box_data
    bl call_r3
    cmp r0, #0
    bne occupied
    subs r6, #1
    beq bury_party
occupied:
    adds r5, #1
    cmp r5, #30
    blo check_capacity
    b run_over
bury_party:
    ldr r7, party_again
    movs r5, #0
    movs r6, #6
bury_slot:
    lsrs r4, r4, #1
    bcc next_party
find_grave:
    movs r0, #13
    movs r1, r5
    movs r2, #5
    ldr r3, get_box_data
    bl call_r3
    cmp r0, #0
    beq put_grave
    adds r5, #1
    b find_grave
put_grave:
    movs r0, #13
    movs r1, r5
    movs r2, r7
    ldr r3, set_box
    bl call_r3
    movs r0, r7
    ldr r3, zero_mon
    bl call_r3
    adds r5, #1
next_party:
    adds r7, #100
    subs r6, #1
    bne bury_slot
    ldr r3, compact_party
    bl call_r3
    ldr r3, count_party
    bl call_r3
    movs r0, #6
    ldr r3, count_alive
    bl call_r3
    cmp r0, #0
    bne bury_complete

// Recover one usable reserve after a wipe. Never read a reserve from Muertos.
    movs r4, #0
reserve_box:
    movs r5, #0
reserve_slot:
    movs r0, r4
    movs r1, r5
    movs r2, #5
    ldr r3, get_box_data
    bl call_r3
    cmp r0, #0
    beq next_reserve
    movs r0, r4
    movs r1, r5
    movs r2, #6
    ldr r3, get_box_data
    bl call_r3
    cmp r0, #0
    bne next_reserve
    ldr r3, count_party
    bl call_r3
    cmp r0, #6
    bhs run_over
    movs r1, #100
    muls r1, r0
    ldr r7, party_again
    adds r7, r7, r1
    movs r0, r4
    movs r1, r5
    ldr r3, get_box_ptr
    bl call_r3
    movs r1, r7
    ldr r3, box_to_mon
    bl call_r3
    movs r0, r4
    movs r1, r5
    ldr r3, zero_box_mon
    bl call_r3
    ldr r3, count_party
    bl call_r3
    b bury_complete
next_reserve:
    adds r5, #1
    cmp r5, #30
    blo reserve_slot
    adds r4, #1
    cmp r4, #13
    blo reserve_box
run_over:
    movs r0, #1
    pop {r4,r5,r6,r7,pc}
bury_complete:
    movs r0, #0
    pop {r4,r5,r6,r7,pc}
call_r3:
    bx r3
.align 2
mask_again: .word 0x020244eb
party_again: .word 0x020244ec
get_box_data: .word 0x080d1d31
get_box_ptr: .word 0x080d2095
set_box: .word 0x080d1f19
zero_mon: .word 0x08067a8d
compact_party: .word 0x080ce90d
count_party: .word 0x0806b53d
count_alive: .word 0x080c7051
box_to_mon: .word 0x08069005
zero_box_mon: .word 0x080d2019


