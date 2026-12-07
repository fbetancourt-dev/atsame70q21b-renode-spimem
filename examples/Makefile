CC = arm-none-eabi-gcc
OBJCOPY = arm-none-eabi-objcopy
SIZE = arm-none-eabi-size

CFLAGS = -mcpu=cortex-m7 -mthumb -mfloat-abi=hard -mfpu=fpv5-d16 -O2 -g -Wall -Wextra -nostdlib -ffreestanding
LDFLAGS = -T same70q21b.ld -nostdlib -Wl,--gc-sections

BUILD_DIR = build
ELF = $(BUILD_DIR)/spimem_example.elf
BIN = $(BUILD_DIR)/spimem_example.bin

all: $(ELF) $(BIN)

$(BUILD_DIR):
	mkdir -p $(BUILD_DIR)

$(BUILD_DIR)/startup.o: startup.c | $(BUILD_DIR)
	$(CC) $(CFLAGS) -c $< -o $@

$(BUILD_DIR)/spimem_example.o: spimem_example.c | $(BUILD_DIR)
	$(CC) $(CFLAGS) -c $< -o $@

$(ELF): $(BUILD_DIR)/startup.o $(BUILD_DIR)/spimem_example.o same70q21b.ld
	$(CC) $(CFLAGS) $(LDFLAGS) $(BUILD_DIR)/startup.o $(BUILD_DIR)/spimem_example.o -o $@
	$(SIZE) $@

$(BIN): $(ELF)
	$(OBJCOPY) -O binary $< $@

clean:
	rm -rf $(BUILD_DIR)

.PHONY: all clean
