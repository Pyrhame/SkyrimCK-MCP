"""Analyse comparative complète de deux fichiers ESP Skyrim SE."""
import struct
import sys
from pathlib import Path

def read_bytes(f, n):
    data = f.read(n)
    if len(data) < n:
        raise EOFError(f"Expected {n} bytes, got {len(data)}")
    return data

def read_uint32(f):
    return struct.unpack('<I', read_bytes(f, 4))[0]

def read_uint16(f):
    return struct.unpack('<H', read_bytes(f, 2))[0]

def read_float(f):
    return struct.unpack('<f', read_bytes(f, 4))[0]

def hex_dump(data, max_bytes=64):
    if len(data) <= max_bytes:
        return data.hex(' ')
    return data[:max_bytes].hex(' ') + f" ... ({len(data)} bytes total)"

def decode_subrecord_value(sig, data):
    """Try to decode known subrecord types."""
    info = []
    if sig == 'HEDR' and len(data) == 12:
        version = struct.unpack('<f', data[0:4])[0]
        num_records = struct.unpack('<I', data[4:8])[0]
        next_id = struct.unpack('<I', data[8:12])[0]
        info.append(f"version={version:.2f}, numRecords={num_records}, nextObjectId=0x{next_id:08X}")
    elif sig == 'CNAM' and len(data) > 0:
        try:
            info.append(f"author='{data.rstrip(b'\\x00').decode('utf-8')}'")
        except:
            pass
    elif sig == 'SNAM' and len(data) > 0:
        try:
            info.append(f"description='{data.rstrip(b'\\x00').decode('utf-8')}'")
        except:
            pass
    elif sig == 'MAST' and len(data) > 0:
        try:
            info.append(f"master='{data.rstrip(b'\\x00').decode('utf-8')}'")
        except:
            pass
    elif sig == 'DATA' and len(data) == 8:
        info.append(f"uint64=0x{struct.unpack('<Q', data)[0]:016X}")
    elif sig == 'INTV' and len(data) == 4:
        info.append(f"value={struct.unpack('<I', data)[0]}")
    elif sig == 'INCC' and len(data) == 4:
        info.append(f"value={struct.unpack('<I', data)[0]}")
    elif sig == 'EDID' and len(data) > 0:
        try:
            info.append(f"editorId='{data.rstrip(b'\\x00').decode('utf-8')}'")
        except:
            pass
    elif sig == 'FULL' and len(data) > 0:
        # Could be lstring index or direct string
        if len(data) == 4:
            info.append(f"lstring_id=0x{struct.unpack('<I', data)[0]:08X}")
        else:
            try:
                info.append(f"name='{data.rstrip(b'\\x00').decode('utf-8')}'")
            except:
                pass
    elif sig == 'DNAM' and len(data) >= 4:
        # Quest flags/data
        if len(data) == 12:
            flags = struct.unpack('<H', data[0:2])[0]
            priority = data[2]
            info.append(f"questFlags=0x{flags:04X}, priority={priority}")
            info.append(f"  raw: {data.hex(' ')}")
        elif len(data) == 4:
            info.append(f"flags=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'ANAM' and len(data) == 4:
        info.append(f"nextAliasId={struct.unpack('<I', data)[0]}")
    elif sig == 'ALST' and len(data) == 4:
        info.append(f"aliasId={struct.unpack('<I', data)[0]}")
    elif sig == 'ALID' and len(data) > 0:
        try:
            info.append(f"aliasName='{data.rstrip(b'\\x00').decode('utf-8')}'")
        except:
            pass
    elif sig == 'FNAM' and len(data) == 4:
        info.append(f"flags=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'ALFI' and len(data) == 4:
        info.append(f"forcedInto=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'ALFR' and len(data) == 4:
        info.append(f"forcedRef=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'ALFE' and len(data) == 4:
        info.append(f"externalAlias_questFormId=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'ALEA' and len(data) == 4:
        info.append(f"externalAlias_aliasId={struct.unpack('<I', data)[0]}")
    elif sig == 'ALED':
        info.append("(alias end marker)")
    elif sig == 'ALFL' and len(data) == 4:
        info.append(f"aliasFlags=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'VTCK' and len(data) == 4:
        info.append(f"voiceType=0x{struct.unpack('<I', data)[0]:08X}")
    elif sig == 'COCT' and len(data) == 4:
        info.append(f"count={struct.unpack('<I', data)[0]}")
    elif len(data) == 4:
        u = struct.unpack('<I', data)[0]
        f_val = struct.unpack('<f', data)[0]
        info.append(f"uint32=0x{u:08X} ({u}), float={f_val:.4f}")
    elif len(data) == 2:
        u = struct.unpack('<H', data)[0]
        info.append(f"uint16=0x{u:04X} ({u})")
    elif len(data) == 1:
        info.append(f"uint8=0x{data[0]:02X} ({data[0]})")
    return info

def parse_vmad(data):
    """Parse VMAD (virtual machine adapter) data in detail."""
    info = []
    pos = 0
    if len(data) < 4:
        info.append(f"  VMAD too short: {len(data)} bytes")
        return info

    version = struct.unpack('<H', data[pos:pos+2])[0]
    pos += 2
    obj_format = struct.unpack('<H', data[pos:pos+2])[0]
    pos += 2
    info.append(f"  VMAD version={version}, objFormat={obj_format}")

    if version not in (2, 5):
        info.append(f"  WARNING: unusual VMAD version {version} (expected 2 or 5)")
    if obj_format not in (1, 2):
        info.append(f"  WARNING: unusual objFormat {obj_format} (expected 1 or 2)")

    if pos + 2 > len(data):
        info.append(f"  VMAD truncated at script count")
        return info

    script_count = struct.unpack('<H', data[pos:pos+2])[0]
    pos += 2
    info.append(f"  scriptCount={script_count}")

    for i in range(script_count):
        if pos + 2 > len(data):
            info.append(f"  VMAD truncated at script {i} name length")
            return info
        name_len = struct.unpack('<H', data[pos:pos+2])[0]
        pos += 2
        if pos + name_len > len(data):
            info.append(f"  VMAD truncated at script {i} name")
            return info
        name = data[pos:pos+name_len].decode('utf-8', errors='replace')
        pos += name_len

        if pos + 1 > len(data):
            info.append(f"  VMAD truncated at script {i} status")
            return info
        status = data[pos]
        pos += 1
        info.append(f"  Script[{i}]: name='{name}', status={status}")

        if pos + 2 > len(data):
            info.append(f"  VMAD truncated at script {i} property count")
            return info
        prop_count = struct.unpack('<H', data[pos:pos+2])[0]
        pos += 2
        info.append(f"    propertyCount={prop_count}")

        for j in range(prop_count):
            if pos + 2 > len(data):
                info.append(f"    VMAD truncated at property {j} name length")
                return info
            pname_len = struct.unpack('<H', data[pos:pos+2])[0]
            pos += 2
            if pos + pname_len > len(data):
                info.append(f"    VMAD truncated at property {j} name")
                return info
            pname = data[pos:pos+pname_len].decode('utf-8', errors='replace')
            pos += pname_len

            if pos + 2 > len(data):
                info.append(f"    VMAD truncated at property {j} type/status")
                return info
            ptype = data[pos]
            pstatus = data[pos+1]
            pos += 2
            info.append(f"    Property[{j}]: name='{pname}', type={ptype}, status={pstatus}")

            # Decode property value based on type
            try:
                if ptype == 1:  # Object
                    if obj_format == 2:
                        if pos + 8 > len(data):
                            info.append(f"      VMAD truncated at object value")
                            return info
                        unused = struct.unpack('<I', data[pos:pos+4])[0]
                        alias_id = struct.unpack('<H', data[pos+4:pos+6])[0]
                        # Actually it's formId(4) + aliasId(2) for v2
                        # Let me re-read: objFormat 2 = formId(4) + aliasId(2)
                        # No, objFormat 2 = unused(2) + aliasId(2) + formId(4)?
                        # Actually: v2 object = uint16 unused + uint16 aliasId + formId uint32
                        # Let me just show raw
                        info.append(f"      objectRef raw: {data[pos:pos+8].hex(' ')}")
                        pos += 8
                    elif obj_format == 1:
                        if pos + 4 > len(data):
                            info.append(f"      VMAD truncated at object value")
                            return info
                        formid = struct.unpack('<I', data[pos:pos+4])[0]
                        info.append(f"      objectRef formId=0x{formid:08X}")
                        pos += 4
                elif ptype == 2:  # String
                    if pos + 2 > len(data):
                        info.append(f"      VMAD truncated at string length")
                        return info
                    slen = struct.unpack('<H', data[pos:pos+2])[0]
                    pos += 2
                    s = data[pos:pos+slen].decode('utf-8', errors='replace')
                    pos += slen
                    info.append(f"      string='{s}'")
                elif ptype == 3:  # Int32
                    val = struct.unpack('<i', data[pos:pos+4])[0]
                    pos += 4
                    info.append(f"      int32={val}")
                elif ptype == 4:  # Float
                    val = struct.unpack('<f', data[pos:pos+4])[0]
                    pos += 4
                    info.append(f"      float={val}")
                elif ptype == 5:  # Bool
                    val = data[pos]
                    pos += 1
                    info.append(f"      bool={val}")
                else:
                    info.append(f"      (unknown property type {ptype}, remaining: {data[pos:pos+16].hex(' ')})")
            except Exception as e:
                info.append(f"      Error decoding property value: {e}")
                return info

    # Check for quest fragments (after scripts)
    if pos < len(data):
        info.append(f"  Remaining VMAD data after scripts: {len(data) - pos} bytes")
        remaining = data[pos:]
        info.append(f"  Remaining hex: {hex_dump(remaining, 128)}")

        # Try to parse quest fragments
        if len(remaining) >= 3:
            frag_unknown = remaining[0]
            info.append(f"  Fragment unknown byte: {frag_unknown}")
            if pos + 1 + 2 <= len(data):
                frag_name_len = struct.unpack('<H', remaining[1:3])[0]
                info.append(f"  Fragment fileName length: {frag_name_len}")
                if 3 + frag_name_len <= len(remaining):
                    frag_name = remaining[3:3+frag_name_len].decode('utf-8', errors='replace')
                    info.append(f"  Fragment fileName: '{frag_name}'")
                    fpos = 3 + frag_name_len
                    if fpos + 2 <= len(remaining):
                        frag_count = struct.unpack('<H', remaining[fpos:fpos+2])[0]
                        info.append(f"  Fragment count: {frag_count}")

    return info

def parse_subrecords(data, record_sig=""):
    """Parse all subrecords from record data."""
    subs = []
    pos = 0
    while pos + 6 <= len(data):
        sig = data[pos:pos+4].decode('ascii', errors='replace')
        size = struct.unpack('<H', data[pos+4:pos+6])[0]
        pos += 6

        if sig == 'XXXX':
            # Extended size marker
            if size == 4 and pos + 4 <= len(data):
                ext_size = struct.unpack('<I', data[pos:pos+4])[0]
                subs.append(('XXXX', 4, data[pos:pos+4], [f"extendedSize={ext_size}"]))
                pos += 4
            continue

        if pos + size > len(data):
            subs.append((sig, size, data[pos:], [f"TRUNCATED: expected {size} bytes, only {len(data)-pos} available"]))
            break

        sub_data = data[pos:pos+size]
        pos += size

        decoded = decode_subrecord_value(sig, sub_data)
        subs.append((sig, size, sub_data, decoded))

    if pos < len(data):
        remaining = len(data) - pos
        subs.append(('???', remaining, data[pos:], [f"UNPARSED trailing data: {remaining} bytes"]))

    return subs

def parse_record_header(f):
    """Parse a record header (not GRUP). Returns dict or None at EOF."""
    sig_bytes = f.read(4)
    if len(sig_bytes) < 4:
        return None
    sig = sig_bytes.decode('ascii', errors='replace')

    data_size = read_uint32(f)
    flags = read_uint32(f)
    form_id = read_uint32(f)
    vc_info = read_uint32(f)  # version control info
    version = read_uint16(f)
    unknown = read_uint16(f)

    return {
        'sig': sig,
        'dataSize': data_size,
        'flags': flags,
        'formId': form_id,
        'vcInfo': vc_info,
        'version': version,
        'unknown': unknown,
    }

def flag_names(flags):
    """Decode record flags."""
    names = []
    flag_map = {
        0x00000001: 'ESM',
        0x00000004: 'Localized',
        0x00000020: 'Deleted',
        0x00000040: 'Constant/HiddenFromLocalMap',
        0x00000080: 'Localized(alt)',
        0x00000100: 'MustUpdateAnims',
        0x00000200: 'Hidden',
        0x00000400: 'StartDead/QuestItem',
        0x00000800: 'InitiallyDisabled',
        0x00001000: 'Ignored',
        0x00040000: 'Compressed',
        0x00080000: 'CantWait',
    }
    for bit, name in flag_map.items():
        if flags & bit:
            names.append(name)
    return ', '.join(names) if names else 'none'

def analyze_esp(filepath):
    """Full analysis of an ESP file."""
    result = {
        'path': filepath,
        'size': Path(filepath).stat().st_size,
        'tes4': None,
        'groups': [],
        'records': [],
        'anomalies': [],
    }

    with open(filepath, 'rb') as f:
        file_size = result['size']

        # Parse TES4 header record
        hdr = parse_record_header(f)
        if hdr is None or hdr['sig'] != 'TES4':
            result['anomalies'].append(f"File does not start with TES4 record! Got: {hdr}")
            return result

        tes4_data = read_bytes(f, hdr['dataSize'])
        tes4_subs = parse_subrecords(tes4_data, 'TES4')
        result['tes4'] = {
            'header': hdr,
            'subrecords': tes4_subs,
        }

        # Parse remaining content (GRUPs and records)
        while f.tell() < file_size:
            pos_before = f.tell()
            sig_bytes = f.read(4)
            if len(sig_bytes) < 4:
                break
            sig = sig_bytes.decode('ascii', errors='replace')

            if sig == 'GRUP':
                grup_size = read_uint32(f)
                label = read_bytes(f, 4)
                grup_type = read_uint32(f)
                stamp = read_uint16(f)
                unknown1 = read_uint16(f)
                version = read_uint16(f)
                unknown2 = read_uint16(f)

                # Label interpretation depends on grup_type
                if grup_type == 0:  # Top-level
                    label_str = label.decode('ascii', errors='replace')
                else:
                    label_str = f"0x{struct.unpack('<I', label)[0]:08X}"

                grup_info = {
                    'offset': pos_before,
                    'size': grup_size,
                    'label': label_str,
                    'type': grup_type,
                    'stamp': stamp,
                    'version': version,
                    'content_size': grup_size - 24,  # 24 = GRUP header size
                }

                # Read all records inside this GRUP
                grup_end = pos_before + grup_size
                grup_records = []

                while f.tell() < grup_end:
                    inner_pos = f.tell()
                    inner_sig = f.read(4)
                    if len(inner_sig) < 4:
                        break
                    inner_sig_str = inner_sig.decode('ascii', errors='replace')

                    if inner_sig_str == 'GRUP':
                        # Nested GRUP
                        inner_size = read_uint32(f)
                        inner_label = read_bytes(f, 4)
                        inner_type = read_uint32(f)
                        inner_stamp = read_uint16(f)
                        inner_unk1 = read_uint16(f)
                        inner_ver = read_uint16(f)
                        inner_unk2 = read_uint16(f)

                        if inner_type == 0:
                            il_str = inner_label.decode('ascii', errors='replace')
                        else:
                            il_str = f"0x{struct.unpack('<I', inner_label)[0]:08X}"

                        inner_grup_info = {
                            'offset': inner_pos,
                            'sig': 'GRUP',
                            'size': inner_size,
                            'label': il_str,
                            'type': inner_type,
                        }

                        # Parse records inside nested GRUP
                        nested_end = inner_pos + inner_size
                        nested_records = []
                        while f.tell() < nested_end:
                            npos = f.tell()
                            nsig = f.read(4)
                            if len(nsig) < 4:
                                break
                            nsig_str = nsig.decode('ascii', errors='replace')
                            if nsig_str == 'GRUP':
                                # Skip deeper nesting for now
                                ns = read_uint32(f)
                                f.seek(npos + ns)
                                continue
                            f.seek(npos)
                            rec = parse_record_header(f)
                            if rec:
                                rec_data = read_bytes(f, rec['dataSize'])
                                if rec['flags'] & 0x00040000:  # Compressed
                                    nested_records.append({**rec, 'subrecords': [], 'compressed': True})
                                else:
                                    rec_subs = parse_subrecords(rec_data, rec['sig'])
                                    nested_records.append({**rec, 'subrecords': rec_subs})

                        inner_grup_info['records'] = nested_records
                        grup_records.append(inner_grup_info)
                    else:
                        f.seek(inner_pos)
                        rec = parse_record_header(f)
                        if rec:
                            rec_data = read_bytes(f, rec['dataSize'])
                            if rec['flags'] & 0x00040000:  # Compressed
                                grup_records.append({**rec, 'subrecords': [], 'compressed': True, 'offset': inner_pos})
                            else:
                                rec_subs = parse_subrecords(rec_data, rec['sig'])
                                grup_records.append({**rec, 'subrecords': rec_subs, 'offset': inner_pos})

                grup_info['records'] = grup_records
                result['groups'].append(grup_info)

                # Verify GRUP size consistency
                actual_end = f.tell()
                if actual_end != grup_end:
                    result['anomalies'].append(
                        f"GRUP '{label_str}' size mismatch: header says end at {grup_end}, actual parse ended at {actual_end}"
                    )
                    f.seek(grup_end)
            else:
                # Record outside GRUP (shouldn't happen after TES4)
                f.seek(pos_before)
                rec = parse_record_header(f)
                if rec:
                    rec_data = read_bytes(f, rec['dataSize'])
                    rec_subs = parse_subrecords(rec_data, rec['sig'])
                    result['anomalies'].append(f"Record '{rec['sig']}' found outside any GRUP at offset {pos_before}")
                    result['records'].append({**rec, 'subrecords': rec_subs, 'offset': pos_before})

    return result

def print_subrecords(subs, indent="    "):
    for sig, size, data, decoded in subs:
        print(f"{indent}{sig} (size={size})")
        if decoded:
            for d in decoded:
                print(f"{indent}  {d}")
        if size <= 64:
            print(f"{indent}  hex: {data.hex(' ')}")
        else:
            print(f"{indent}  hex: {data[:64].hex(' ')} ... ({size} bytes)")

def print_record(rec, indent="  "):
    sig = rec.get('sig', '???')
    print(f"{indent}Record: {sig}")
    print(f"{indent}  formId=0x{rec['formId']:08X}, dataSize={rec['dataSize']}, flags=0x{rec['flags']:08X} [{flag_names(rec['flags'])}]")
    print(f"{indent}  version={rec['version']}, unknown=0x{rec['unknown']:04X}")
    if rec.get('compressed'):
        print(f"{indent}  [COMPRESSED - subrecords not parsed]")
    else:
        for sig_s, size, data, decoded in rec.get('subrecords', []):
            print(f"{indent}  {sig_s} (size={size})")
            if decoded:
                for d in decoded:
                    print(f"{indent}    {d}")
            if sig_s == 'VMAD':
                vmad_info = parse_vmad(data)
                for line in vmad_info:
                    print(f"{indent}    {line}")
            if size <= 64:
                print(f"{indent}    hex: {data.hex(' ')}")
            else:
                print(f"{indent}    hex: {data[:64].hex(' ')} ... ({size} bytes)")

def main():
    our_esp = r"c:\Users\marcd\source\repos\SkyrimCK-MCP\output\SkyrimTTS_AutoWalk.esp"
    ref_esp = r"c:\Users\marcd\source\repos\SkyrimAccessibility\accessibility.esp"

    print("=" * 80)
    print("ANALYSE COMPARATIVE ESP")
    print("=" * 80)

    # Analyze both
    print(f"\nParsing our ESP: {our_esp}")
    our = analyze_esp(our_esp)
    print(f"  File size: {our['size']} bytes")

    print(f"\nParsing reference ESP: {ref_esp}")
    ref = analyze_esp(ref_esp)
    print(f"  File size: {ref['size']} bytes")

    # === TES4 HEADER COMPARISON ===
    print("\n" + "=" * 80)
    print("TES4 HEADER COMPARISON")
    print("=" * 80)

    our_h = our['tes4']['header']
    ref_h = ref['tes4']['header']

    fields = ['dataSize', 'flags', 'formId', 'vcInfo', 'version', 'unknown']
    for field in fields:
        ov = our_h[field]
        rv = ref_h[field]
        match = "OK" if ov == rv else "DIFFER"
        if field in ('flags', 'formId', 'vcInfo'):
            print(f"  {field}: ours=0x{ov:08X} [{flag_names(ov) if field=='flags' else ''}]  ref=0x{rv:08X} [{flag_names(rv) if field=='flags' else ''}]  [{match}]")
        elif field in ('version',):
            print(f"  {field}: ours={ov}  ref={rv}  [{match}]")
        else:
            print(f"  {field}: ours={ov}  ref={rv}  [{match}]")

    print("\n--- Our TES4 subrecords ---")
    print_subrecords(our['tes4']['subrecords'])

    print("\n--- Reference TES4 subrecords ---")
    print_subrecords(ref['tes4']['subrecords'])

    # === OUR ESP - FULL DUMP ===
    print("\n" + "=" * 80)
    print("OUR ESP - COMPLETE STRUCTURE")
    print("=" * 80)

    for gi, g in enumerate(our['groups']):
        print(f"\nGRUP #{gi}: label='{g['label']}', type={g['type']}, size={g['size']}, contentSize={g['content_size']}")
        print(f"  offset={g['offset']}, stamp={g['stamp']}, version={g['version']}")
        for rec in g.get('records', []):
            if rec.get('sig') == 'GRUP' or 'label' in rec:
                print(f"  Nested GRUP: label='{rec.get('label')}', type={rec.get('type')}, size={rec.get('size')}")
                for nrec in rec.get('records', []):
                    print_record(nrec, "    ")
            else:
                print_record(rec)

    for rec in our.get('records', []):
        print_record(rec)

    # === REFERENCE ESP - QUST records ===
    print("\n" + "=" * 80)
    print("REFERENCE ESP - STRUCTURE OVERVIEW + FIRST QUST")
    print("=" * 80)

    qust_found = False
    for gi, g in enumerate(ref['groups']):
        print(f"\nGRUP #{gi}: label='{g['label']}', type={g['type']}, size={g['size']}, contentSize={g['content_size']}")
        for rec in g.get('records', []):
            if rec.get('sig') == 'GRUP' or 'label' in rec:
                print(f"  Nested GRUP: label='{rec.get('label')}', type={rec.get('type')}, size={rec.get('size')}")
                for nrec in rec.get('records', []):
                    if nrec.get('sig') == 'QUST' and not qust_found:
                        print(f"\n  --- FIRST QUST RECORD (detailed) ---")
                        print_record(nrec, "    ")
                        qust_found = True
                    else:
                        print(f"  Record: {nrec.get('sig', '???')}, formId=0x{nrec['formId']:08X}, dataSize={nrec['dataSize']}, flags=0x{nrec['flags']:08X}")
            else:
                if rec.get('sig') == 'QUST' and not qust_found:
                    print(f"\n  --- FIRST QUST RECORD (detailed) ---")
                    print_record(rec)
                    qust_found = True
                else:
                    sig = rec.get('sig', '???')
                    print(f"  Record: {sig}, formId=0x{rec['formId']:08X}, dataSize={rec['dataSize']}, flags=0x{rec['flags']:08X}")

    # === ANOMALIES ===
    print("\n" + "=" * 80)
    print("ANOMALIES")
    print("=" * 80)

    print("\n--- Our ESP anomalies ---")
    if our['anomalies']:
        for a in our['anomalies']:
            print(f"  !! {a}")
    else:
        print("  (none)")

    print("\n--- Reference ESP anomalies ---")
    if ref['anomalies']:
        for a in ref['anomalies']:
            print(f"  !! {a}")
    else:
        print("  (none)")

    # === SIZE VERIFICATION ===
    print("\n" + "=" * 80)
    print("SIZE VERIFICATION - OUR ESP")
    print("=" * 80)

    # TES4 record total size: 24 (header) + dataSize
    tes4_total = 24 + our_h['dataSize']
    print(f"  TES4: header(24) + data({our_h['dataSize']}) = {tes4_total} bytes")

    total_accounted = tes4_total
    for g in our['groups']:
        print(f"  GRUP '{g['label']}': {g['size']} bytes (header 24 + content {g['content_size']})")
        total_accounted += g['size']

    print(f"  Total accounted: {total_accounted} bytes")
    print(f"  File size: {our['size']} bytes")
    if total_accounted != our['size']:
        print(f"  !! MISMATCH: {our['size'] - total_accounted} bytes unaccounted")
    else:
        print(f"  OK: sizes match")

    # === KEY DIFFERENCES SUMMARY ===
    print("\n" + "=" * 80)
    print("KEY DIFFERENCES SUMMARY")
    print("=" * 80)

    # Compare TES4 flags
    if our_h['flags'] != ref_h['flags']:
        print(f"\n  TES4 flags differ:")
        print(f"    Ours: 0x{our_h['flags']:08X} [{flag_names(our_h['flags'])}]")
        print(f"    Ref:  0x{ref_h['flags']:08X} [{flag_names(ref_h['flags'])}]")

    # Compare TES4 version
    if our_h['version'] != ref_h['version']:
        print(f"\n  TES4 version differs: ours={our_h['version']}, ref={ref_h['version']}")

    # Compare HEDR
    our_hedr = None
    ref_hedr = None
    for sig, size, data, _ in our['tes4']['subrecords']:
        if sig == 'HEDR':
            our_hedr = data
    for sig, size, data, _ in ref['tes4']['subrecords']:
        if sig == 'HEDR':
            ref_hedr = data

    if our_hedr and ref_hedr:
        our_ver = struct.unpack('<f', our_hedr[0:4])[0]
        ref_ver = struct.unpack('<f', ref_hedr[0:4])[0]
        if our_ver != ref_ver:
            print(f"\n  HEDR version differs: ours={our_ver:.2f}, ref={ref_ver:.2f}")
        our_next = struct.unpack('<I', our_hedr[8:12])[0]
        ref_next = struct.unpack('<I', ref_hedr[8:12])[0]
        print(f"\n  HEDR nextObjectId: ours=0x{our_next:08X}, ref=0x{ref_next:08X}")

    # Compare masters
    our_masters = [data.rstrip(b'\x00').decode() for sig, _, data, _ in our['tes4']['subrecords'] if sig == 'MAST']
    ref_masters = [data.rstrip(b'\x00').decode() for sig, _, data, _ in ref['tes4']['subrecords'] if sig == 'MAST']
    print(f"\n  Masters - ours: {our_masters}")
    print(f"  Masters - ref:  {ref_masters}")

    # Subrecord types in TES4
    our_sub_types = [sig for sig, _, _, _ in our['tes4']['subrecords']]
    ref_sub_types = [sig for sig, _, _, _ in ref['tes4']['subrecords']]
    print(f"\n  TES4 subrecord types - ours: {our_sub_types}")
    print(f"  TES4 subrecord types - ref:  {ref_sub_types}")

    # GRUP types
    our_grup_labels = [g['label'] for g in our['groups']]
    ref_grup_labels = [g['label'] for g in ref['groups']]
    print(f"\n  GRUP labels - ours: {our_grup_labels}")
    print(f"  GRUP labels - ref:  {ref_grup_labels}")

if __name__ == '__main__':
    main()
