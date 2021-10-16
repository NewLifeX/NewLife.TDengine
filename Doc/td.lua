do
    local p_TD = Proto("TD","TDengine Protocol")

    local f_version = ProtoField.uint8("TD.version", "version", base.DEC)
    local f_security = ProtoField.uint8("TD.security", "security", base.DEC)
    local f_tranId = ProtoField.uint16("TD.tranId", "tranId", base.HEX)
    local f_linkUid = ProtoField.uint32("TD.linkUid", "linkUid", base.HEX)
    local f_ahandle = ProtoField.uint64("TD.ahandle", "ahandle", base.HEX)
    local f_sourceId = ProtoField.uint32("TD.sourceId", "sourceId", base.DEC)
    local f_destId = ProtoField.uint32("TD.destId", "destId", base.DEC)
    local f_destIp = ProtoField.uint32("TD.destIp", "destIp", base.DEC)
    local f_user = ProtoField.string("TD.user", "user")
    local f_port = ProtoField.uint16("TD.port", "port", base.DEC)
    local f_reserved = ProtoField.uint8("TD.reserved", "reserved", base.DEC)
    local f_msgType = ProtoField.uint8("TD.msgType", "msgType", base.DEC)
    local f_msgLen = ProtoField.uint32("TD.msgLen", "msgLen", base.DEC)
    local f_msgVer = ProtoField.uint32("TD.msgVer", "msgVer", base.HEX)
    local f_code = ProtoField.uint32("TD.code", "code", base.DEC)
    local f_payload = ProtoField.bytes("TD.payload", "payload", base.SPACE)

    p_TD.fields = {f_version, f_security, f_tranId, f_linkUid, f_ahandle, f_sourceId, f_destId, f_destIp, f_user, f_port, f_reserved, f_msgType, f_msgLen, f_msgVer, f_code, f_payload}
    
    local data_dis = Dissector.get("data")
    
    local function TD_dissector(buf,pkt,root)
        local buf_len = buf:len();
        if buf_len < 68 then return false end

        local v_version = buf(0, 1)
        if (v_version:uint() ~= 0x01)
        then return false end

        local v_security = buf(1, 1)
        local v_tranId = buf(2, 2):le_uint()
        local v_linkUid = buf(4, 4):le_uint()
        local v_ahandle = buf(8, 8):le_uint64()
        local v_sourceId = buf(16, 4)
        local v_destId = buf(20, 4)
        local v_destIp = buf(24, 4)
        local v_user = buf(28, 24):string()
        local v_port = buf(52, 2)
        local v_reserved = buf(54, 1)
        local v_msgType = buf(55, 1)
        local v_msgLen = buf(56, 4):uint()
        local v_msgVer = buf(60, 4)
        local v_code = buf(64, 4)

        local mlen = v_msgLen-68
        if buf_len < mlen then mlen=1 end
        local v_payload = buf(68, mlen)
        
        local t = root:add(p_TD,buf)
        pkt.cols.protocol = "TDengine"
        t:add(f_version, v_version)
        t:add(f_security, v_security)
        t:add(f_tranId, v_tranId)
        t:add(f_linkUid, v_linkUid)
        t:add(f_ahandle, v_ahandle)
        t:add(f_sourceId, v_sourceId)
        t:add(f_destId, v_destId)
        --t:add(f_destIp, v_destIp)
        t:add(f_user, v_user)
        --t:add(f_port, v_port)
        t:add(f_msgType, v_msgType)
        t:add(f_msgLen, v_msgLen)
        t:add(f_msgVer, v_msgVer)
        --t:add(f_code, v_code)
        t:add(f_payload, v_payload)
        
        return true
    end
    
    function p_TD.dissector(buf,pkt,root) 
        if TD_dissector(buf,pkt,root) then
            --valid TD diagram
        else
            data_dis:call(buf,pkt,root)
        end
    end
    
    local udp_encap_table = DissectorTable.get("udp.port")
    udp_encap_table:add(6030, p_TD)
    
    local tcp_encap_table = DissectorTable.get("tcp.port")
    tcp_encap_table:add(6030, p_TD)
end