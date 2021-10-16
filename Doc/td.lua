do
    local p_TD = Proto("TD","TDengine")

    local f_version = ProtoField.uint8("TD.version", "version", base.DEC)
    local f_security = ProtoField.uint8("TD.security", "security", base.DEC)
    local f_tranId = ProtoField.uint16("TD.tranId", "tranId", base.HEX)
    local f_linkUid = ProtoField.uint32("TD.linkUid", "linkUid", base.HEX)
    local f_ahandle = ProtoField.uint64("TD.ahandle", "ahandle", base.HEX)
    local f_sourceId = ProtoField.uint32("TD.sourceId", "sourceId", base.DEC)
    local f_destId = ProtoField.uint32("TD.destId", "destId", base.DEC)
    local f_destIp = ProtoField.uint32("TD.destIp", "destIp", base.DEC)
    local f_user = ProtoField.string("TD.user", "user")

    p_TD.fields = {f_version, f_security, f_tranId, f_linkUid, f_ahandle, f_sourceId, f_destId, f_destIp, f_user}
    
    local data_dis = Dissector.get("data")
    
    local function TD_dissector(buf,pkt,root)
        local buf_len = buf:len();
        if buf_len < 26 then return false end

        local v_version = buf(0, 1)
        if (v_version:uint() ~= 0x01)
        then return false end

        local v_security = buf(1, 1)
        local v_tranId = buf(2, 2)
        local v_linkUid = buf(4, 4):uint()
        local v_ahandle = buf(8, 8)
        local v_sourceId = buf(16, 4):uint()
        local v_destId = buf(20, 4):uint()
        local v_destIp = buf(24, 4):uint()
        local v_user = buf(28, 24)
        
        local t = root:add(p_TD,buf)
        pkt.cols.protocol = "TDengine"
        t:add(f_version, v_version)
        t:add(f_security, v_security)
        t:add(f_tranId, v_tranId)
        t:add(f_linkUid, v_linkUid)
        t:add(f_ahandle, v_ahandle)
        t:add(f_sourceId, v_sourceId)
        t:add(f_destId, v_destId)
        t:add(f_destIp, v_destIp)
        t:add(f_user, v_user)
        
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